import { readFile } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';
import { tx } from './db.js';
import {
  hashPassword, verifyPassword, createSession, userForToken, destroySession, parseCookies,
} from './auth.js';

const PUBLIC_DIR = fileURLToPath(new URL('../public/', import.meta.url));
const COOKIE = 'aczen_session';
const MIME = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8', '.svg': 'image/svg+xml', '.ico': 'image/x-icon',
  '.png': 'image/png', '.json': 'application/json',
};
const STATUSES = ['open', 'in_progress', 'done'];
const PRIORITIES = ['low', 'normal', 'high'];

class HttpError extends Error {
  constructor(status, message) { super(message); this.status = status; }
}
const bad = (msg) => new HttpError(400, msg);
const forbidden = (msg = 'You do not have access to that.') => new HttpError(403, msg);
const notFound = (msg = 'Not found.') => new HttpError(404, msg);

function str(v, field, { required = false, max = 2000 } = {}) {
  if (v === undefined || v === null) {
    if (required) throw bad(`${field} is required.`);
    return undefined;
  }
  const s = String(v).trim();
  if (required && !s) throw bad(`${field} is required.`);
  if (s.length > max) throw bad(`${field} is too long.`);
  return s;
}
function id(v, field) {
  if (v === undefined || v === null || v === '') return null;
  const n = Number(v);
  if (!Number.isInteger(n) || n <= 0) throw bad(`${field} is not valid.`);
  return n;
}
function oneOf(v, list, field) {
  if (v === undefined) return undefined;
  if (!list.includes(v)) throw bad(`${field} must be one of: ${list.join(', ')}.`);
  return v;
}
function dateOrNull(v) {
  if (v === undefined) return undefined;
  if (v === null || v === '') return null;
  if (!/^\d{4}-\d{2}-\d{2}$/.test(String(v))) throw bad('due_date must look like 2026-12-31.');
  return String(v);
}

// --- tiny router -----------------------------------------------------------
function makeRouter() {
  const routes = [];
  const add = (method) => (path, opts, handler) => {
    if (typeof opts === 'function') { handler = opts; opts = {}; }
    const keys = [];
    const re = new RegExp('^' + path.replace(/:(\w+)/g, (_, k) => { keys.push(k); return '([^/]+)'; }) + '$');
    routes.push({ method, re, keys, handler, auth: opts.auth ?? 'user' });
  };
  const match = (method, pathname) => {
    let pathMatched = false;
    for (const r of routes) {
      const m = pathname.match(r.re);
      if (!m) continue;
      pathMatched = true;
      if (r.method !== method) continue;
      const params = {};
      r.keys.forEach((k, i) => { params[k] = decodeURIComponent(m[i + 1]); });
      return { route: r, params };
    }
    return pathMatched ? { methodNotAllowed: true } : null;
  };
  return { get: add('GET'), post: add('POST'), patch: add('PATCH'), del: add('DELETE'), match };
}

export function createApp(db, { allowSignup = true, secureCookies = false } = {}) {
  const r = makeRouter();

  // --- helpers that read the db -------------------------------------------
  const memberDeptIds = (userId) =>
    db.prepare('SELECT department_id FROM department_members WHERE user_id = ?').all(userId).map((x) => x.department_id);
  const isMember = (userId, deptId) =>
    !!db.prepare('SELECT 1 FROM department_members WHERE user_id = ? AND department_id = ?').get(userId, deptId);
  const requireAdmin = (user) => { if (user.role !== 'admin') throw forbidden('Only an admin can do that.'); };
  const requireDeptAccess = (user, deptId) => {
    if (!db.prepare('SELECT 1 FROM departments WHERE id = ?').get(deptId)) throw notFound('Department not found.');
    if (user.role !== 'admin' && !isMember(user.id, deptId)) throw forbidden('Join this department to see its tasks.');
  };

  const TASK_SELECT = `
    SELECT t.*, d.name AS department_name, a.name AS assignee_name, c.name AS created_by_name,
           j.name AS job_name
    FROM tasks t
    LEFT JOIN departments d ON d.id = t.department_id
    LEFT JOIN users a ON a.id = t.assignee_id
    LEFT JOIN users c ON c.id = t.created_by
    LEFT JOIN jobs j ON j.id = t.job_id`;

  function decorate(tasks) {
    if (!tasks.length) return tasks;
    const ids = tasks.map((t) => t.id);
    const ph = ids.map(() => '?').join(',');
    const skills = db.prepare(
      `SELECT ts.task_id, s.id, s.name FROM task_skills ts JOIN skills s ON s.id = ts.skill_id
       WHERE ts.task_id IN (${ph}) ORDER BY s.name`).all(...ids);
    const mats = db.prepare(
      `SELECT tm.task_id, m.id, m.name, m.unit, tm.quantity FROM task_materials tm
       JOIN materials m ON m.id = tm.material_id WHERE tm.task_id IN (${ph}) ORDER BY m.name`).all(...ids);
    return tasks.map((t) => ({
      ...t,
      kind: t.department_id ? 'department' : 'personal',
      skills: skills.filter((s) => s.task_id === t.id).map(({ id, name }) => ({ id, name })),
      materials: mats.filter((m) => m.task_id === t.id)
        .map(({ id, name, unit, quantity }) => ({ id, name, unit, quantity })),
    }));
  }

  function loadTask(taskId) {
    const t = db.prepare(`${TASK_SELECT} WHERE t.id = ?`).get(taskId);
    if (!t) throw notFound('Task not found.');
    return t;
  }
  function canSee(user, t) {
    if (t.assignee_id === user.id || t.created_by === user.id) return true;
    if (!t.department_id) return false; // personal tasks are private
    return user.role === 'admin' || isMember(user.id, t.department_id);
  }
  function getVisibleTask(user, taskId) {
    const t = loadTask(taskId);
    if (!canSee(user, t)) throw notFound('Task not found.');
    return t;
  }

  function setLinks(taskId, body) {
    if (body.skill_ids !== undefined) {
      if (!Array.isArray(body.skill_ids)) throw bad('skill_ids must be a list.');
      db.prepare('DELETE FROM task_skills WHERE task_id = ?').run(taskId);
      const ins = db.prepare('INSERT OR IGNORE INTO task_skills (task_id, skill_id) VALUES (?, ?)');
      for (const s of body.skill_ids) {
        const sid = id(s, 'skill');
        if (!db.prepare('SELECT 1 FROM skills WHERE id = ?').get(sid)) throw bad('Unknown skill.');
        ins.run(taskId, sid);
      }
    }
    if (body.materials !== undefined) {
      if (!Array.isArray(body.materials)) throw bad('materials must be a list.');
      db.prepare('DELETE FROM task_materials WHERE task_id = ?').run(taskId);
      const ins = db.prepare('INSERT OR REPLACE INTO task_materials (task_id, material_id, quantity) VALUES (?, ?, ?)');
      for (const m of body.materials) {
        const mid = id(m?.material_id, 'material');
        if (!db.prepare('SELECT 1 FROM materials WHERE id = ?').get(mid)) throw bad('Unknown material.');
        const q = m.quantity === undefined ? 1 : Number(m.quantity);
        if (!Number.isFinite(q) || q <= 0) throw bad('Material quantity must be more than 0.');
        ins.run(taskId, mid, q);
      }
    }
  }
  function checkJob(jobId) {
    if (jobId && !db.prepare('SELECT 1 FROM jobs WHERE id = ?').get(jobId)) throw bad('Unknown job.');
  }

  // --- auth ----------------------------------------------------------------
  r.get('/api/config', { auth: 'none' }, () => {
    const hasUsers = !!db.prepare('SELECT 1 FROM users LIMIT 1').get();
    return { signupOpen: allowSignup || !hasUsers, firstUser: !hasUsers };
  });

  r.post('/api/auth/register', { auth: 'none' }, ({ body, res }) => {
    const name = str(body.name, 'Name', { required: true, max: 100 });
    const email = str(body.email, 'Email', { required: true, max: 200 }).toLowerCase();
    const password = String(body.password ?? '');
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) throw bad('Enter a valid email.');
    if (password.length < 8) throw bad('Password must be at least 8 characters.');
    const hasUsers = !!db.prepare('SELECT 1 FROM users LIMIT 1').get();
    if (hasUsers && !allowSignup) throw forbidden('Sign-up is closed. Ask an admin to add you.');
    if (db.prepare('SELECT 1 FROM users WHERE email = ?').get(email)) throw bad('That email already has an account.');
    const role = hasUsers ? 'member' : 'admin'; // first person in runs the place
    const { lastInsertRowid } = db.prepare(
      'INSERT INTO users (name, email, password_hash, role) VALUES (?, ?, ?, ?)').run(name, email, hashPassword(password), role);
    startSession(res, Number(lastInsertRowid));
    return { status: 201, body: { user: { id: Number(lastInsertRowid), name, email, role } } };
  });

  r.post('/api/auth/login', { auth: 'none' }, ({ body, res }) => {
    const email = String(body.email ?? '').trim().toLowerCase();
    const u = db.prepare('SELECT * FROM users WHERE email = ?').get(email);
    if (!u || !verifyPassword(String(body.password ?? ''), u.password_hash)) {
      throw new HttpError(401, 'Email or password is wrong.');
    }
    startSession(res, u.id);
    return { user: { id: u.id, name: u.name, email: u.email, role: u.role } };
  });

  r.post('/api/auth/logout', { auth: 'none' }, ({ req, res }) => {
    destroySession(db, parseCookies(req.headers.cookie)[COOKIE]);
    res.setHeader('Set-Cookie', cookie('', 0));
    return { ok: true };
  });

  function cookie(value, maxAge) {
    return `${COOKIE}=${value}; Path=/; HttpOnly; SameSite=Lax; Max-Age=${maxAge}${secureCookies ? '; Secure' : ''}`;
  }
  function startSession(res, userId) {
    const { token, maxAge } = createSession(db, userId);
    res.setHeader('Set-Cookie', cookie(token, maxAge));
  }

  r.get('/api/me', ({ user }) => ({
    user,
    department_ids: memberDeptIds(user.id),
  }));

  r.patch('/api/me', ({ user, body }) => {
    const name = str(body.name, 'Name', { max: 100 });
    if (name !== undefined) {
      if (!name) throw bad('Name is required.');
      db.prepare('UPDATE users SET name = ? WHERE id = ?').run(name, user.id);
    }
    if (body.new_password !== undefined) {
      const u = db.prepare('SELECT password_hash FROM users WHERE id = ?').get(user.id);
      if (!verifyPassword(String(body.current_password ?? ''), u.password_hash)) throw bad('Current password is wrong.');
      if (String(body.new_password).length < 8) throw bad('Password must be at least 8 characters.');
      db.prepare('UPDATE users SET password_hash = ? WHERE id = ?').run(hashPassword(String(body.new_password)), user.id);
    }
    return { ok: true };
  });

  // --- users (admin) -------------------------------------------------------
  r.get('/api/users', ({ user }) => {
    requireAdmin(user);
    const users = db.prepare('SELECT id, name, email, role, created_at FROM users ORDER BY name').all();
    const memb = db.prepare('SELECT user_id, department_id FROM department_members').all();
    return users.map((u) => ({ ...u, department_ids: memb.filter((m) => m.user_id === u.id).map((m) => m.department_id) }));
  });

  r.post('/api/users', ({ user, body }) => {
    requireAdmin(user);
    const name = str(body.name, 'Name', { required: true, max: 100 });
    const email = str(body.email, 'Email', { required: true, max: 200 }).toLowerCase();
    const password = String(body.password ?? '');
    if (password.length < 8) throw bad('Password must be at least 8 characters.');
    const role = oneOf(body.role ?? 'member', ['admin', 'member'], 'role');
    if (db.prepare('SELECT 1 FROM users WHERE email = ?').get(email)) throw bad('That email already has an account.');
    const { lastInsertRowid } = db.prepare(
      'INSERT INTO users (name, email, password_hash, role) VALUES (?, ?, ?, ?)').run(name, email, hashPassword(password), role);
    return { status: 201, body: { id: Number(lastInsertRowid), name, email, role } };
  });

  r.patch('/api/users/:id', ({ user, params, body }) => {
    requireAdmin(user);
    const uid = id(params.id, 'user');
    const target = db.prepare('SELECT id, role FROM users WHERE id = ?').get(uid);
    if (!target) throw notFound('User not found.');
    const role = oneOf(body.role, ['admin', 'member'], 'role');
    if (role) {
      if (target.role === 'admin' && role !== 'admin') {
        const admins = db.prepare("SELECT COUNT(*) n FROM users WHERE role = 'admin'").get().n;
        if (admins <= 1) throw bad('There must be at least one admin.');
      }
      db.prepare('UPDATE users SET role = ? WHERE id = ?').run(role, uid);
    }
    return { ok: true };
  });

  // --- departments ---------------------------------------------------------
  r.get('/api/departments', ({ user }) => {
    const mine = new Set(memberDeptIds(user.id));
    return db.prepare(`
      SELECT d.*,
        (SELECT COUNT(*) FROM department_members m WHERE m.department_id = d.id) AS member_count,
        (SELECT COUNT(*) FROM tasks t WHERE t.department_id = d.id AND t.assignee_id IS NULL AND t.status != 'done') AS available_count,
        (SELECT COUNT(*) FROM tasks t WHERE t.department_id = d.id AND t.status != 'done') AS active_count
      FROM departments d ORDER BY d.name`).all()
      .map((d) => ({ ...d, is_member: mine.has(d.id) }));
  });

  r.post('/api/departments', ({ user, body }) => {
    requireAdmin(user);
    const name = str(body.name, 'Name', { required: true, max: 100 });
    const description = str(body.description, 'Description') ?? '';
    if (db.prepare('SELECT 1 FROM departments WHERE name = ?').get(name)) throw bad('A department with that name exists.');
    const { lastInsertRowid } = db.prepare('INSERT INTO departments (name, description) VALUES (?, ?)').run(name, description);
    return { status: 201, body: db.prepare('SELECT * FROM departments WHERE id = ?').get(lastInsertRowid) };
  });

  r.patch('/api/departments/:id', ({ user, params, body }) => {
    requireAdmin(user);
    const did = id(params.id, 'department');
    if (!db.prepare('SELECT 1 FROM departments WHERE id = ?').get(did)) throw notFound('Department not found.');
    const name = str(body.name, 'Name', { max: 100 });
    const description = str(body.description, 'Description');
    if (name !== undefined) {
      if (!name) throw bad('Name is required.');
      db.prepare('UPDATE departments SET name = ? WHERE id = ?').run(name, did);
    }
    if (description !== undefined) db.prepare('UPDATE departments SET description = ? WHERE id = ?').run(description, did);
    return db.prepare('SELECT * FROM departments WHERE id = ?').get(did);
  });

  r.del('/api/departments/:id', ({ user, params }) => {
    requireAdmin(user);
    db.prepare('DELETE FROM departments WHERE id = ?').run(id(params.id, 'department'));
    return { ok: true };
  });

  r.get('/api/departments/:id/members', ({ user, params }) => {
    const did = id(params.id, 'department');
    requireDeptAccess(user, did);
    return db.prepare(`SELECT u.id, u.name, u.email FROM department_members m JOIN users u ON u.id = m.user_id
      WHERE m.department_id = ? ORDER BY u.name`).all(did);
  });

  // Anyone can join or leave a department themselves; admins can add or remove anyone.
  r.post('/api/departments/:id/members', ({ user, params, body }) => {
    const did = id(params.id, 'department');
    if (!db.prepare('SELECT 1 FROM departments WHERE id = ?').get(did)) throw notFound('Department not found.');
    const uid = body.user_id === undefined ? user.id : id(body.user_id, 'user');
    if (uid !== user.id) requireAdmin(user);
    if (!db.prepare('SELECT 1 FROM users WHERE id = ?').get(uid)) throw notFound('User not found.');
    db.prepare('INSERT OR IGNORE INTO department_members (department_id, user_id) VALUES (?, ?)').run(did, uid);
    return { ok: true };
  });

  r.del('/api/departments/:id/members/:userId', ({ user, params }) => {
    const did = id(params.id, 'department');
    const uid = params.userId === 'me' ? user.id : id(params.userId, 'user');
    if (uid !== user.id) requireAdmin(user);
    db.prepare('DELETE FROM department_members WHERE department_id = ? AND user_id = ?').run(did, uid);
    return { ok: true };
  });

  // --- tasks ---------------------------------------------------------------
  // scope=mine: everything assigned to me plus my personal tasks.
  // scope=department&department_id=N: that department's tasks.
  //   available=1 limits it to unclaimed, unfinished tasks.
  r.get('/api/tasks', ({ user, query }) => {
    const scope = query.get('scope') || 'mine';
    const where = [];
    const args = [];
    if (scope === 'mine') {
      where.push('(t.assignee_id = ? OR (t.department_id IS NULL AND t.created_by = ?))');
      args.push(user.id, user.id);
    } else if (scope === 'department') {
      const did = id(query.get('department_id'), 'department_id');
      if (!did) throw bad('department_id is required.');
      requireDeptAccess(user, did);
      where.push('t.department_id = ?');
      args.push(did);
      if (query.get('available') === '1') where.push("t.assignee_id IS NULL AND t.status != 'done'");
    } else {
      throw bad('scope must be mine or department.');
    }
    const status = query.get('status');
    if (status) { oneOf(status, STATUSES, 'status'); where.push('t.status = ?'); args.push(status); }
    const rows = db.prepare(`${TASK_SELECT} WHERE ${where.join(' AND ')}
      ORDER BY CASE t.status WHEN 'in_progress' THEN 0 WHEN 'open' THEN 1 ELSE 2 END,
               CASE t.priority WHEN 'high' THEN 0 WHEN 'normal' THEN 1 ELSE 2 END,
               t.due_date IS NULL, t.due_date, t.id DESC`).all(...args);
    return decorate(rows);
  });

  r.post('/api/tasks', ({ user, body }) => {
    const title = str(body.title, 'Title', { required: true, max: 200 });
    const description = str(body.description, 'Description', { max: 10000 }) ?? '';
    const priority = oneOf(body.priority ?? 'normal', PRIORITIES, 'priority');
    const due = dateOrNull(body.due_date) ?? null;
    const deptId = id(body.department_id, 'department');
    const jobId = id(body.job_id, 'job');
    let assignee = user.id; // personal tasks are always mine
    if (deptId) {
      requireDeptAccess(user, deptId);
      assignee = body.assign_to_me ? user.id : null;
    }
    checkJob(jobId);
    const newId = tx(db, () => {
      const { lastInsertRowid } = db.prepare(`INSERT INTO tasks
        (title, description, priority, due_date, department_id, assignee_id, job_id, created_by,
         status) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)`).run(
        title, description, priority, due, deptId, assignee, jobId, user.id,
        assignee && deptId ? 'in_progress' : 'open');
      setLinks(Number(lastInsertRowid), body);
      return Number(lastInsertRowid);
    });
    return { status: 201, body: decorate([loadTask(newId)])[0] };
  });

  r.get('/api/tasks/:id', ({ user, params }) => decorate([getVisibleTask(user, id(params.id, 'task'))])[0]);

  r.patch('/api/tasks/:id', ({ user, params, body }) => {
    const t = getVisibleTask(user, id(params.id, 'task'));
    const sets = [];
    const args = [];
    const put = (col, v) => { if (v !== undefined) { sets.push(`${col} = ?`); args.push(v); } };
    const title = str(body.title, 'Title', { max: 200 });
    if (title === '') throw bad('Title is required.');
    put('title', title);
    put('description', str(body.description, 'Description', { max: 10000 }));
    put('status', oneOf(body.status, STATUSES, 'status'));
    put('priority', oneOf(body.priority, PRIORITIES, 'priority'));
    put('due_date', dateOrNull(body.due_date));
    if (body.job_id !== undefined) { const j = id(body.job_id, 'job'); checkJob(j); put('job_id', j); }
    tx(db, () => {
      if (sets.length) {
        db.prepare(`UPDATE tasks SET ${sets.join(', ')}, updated_at = datetime('now') WHERE id = ?`).run(...args, t.id);
      }
      setLinks(t.id, body);
    });
    return decorate([loadTask(t.id)])[0];
  });

  r.del('/api/tasks/:id', ({ user, params }) => {
    const t = getVisibleTask(user, id(params.id, 'task'));
    if (t.created_by !== user.id && user.role !== 'admin') throw forbidden('Only the person who made this task or an admin can delete it.');
    db.prepare('DELETE FROM tasks WHERE id = ?').run(t.id);
    return { ok: true };
  });

  r.post('/api/tasks/:id/claim', ({ user, params }) => {
    const t = getVisibleTask(user, id(params.id, 'task'));
    if (!t.department_id) throw bad('Personal tasks are already yours.');
    if (t.assignee_id && t.assignee_id !== user.id) throw new HttpError(409, `${t.assignee_name} already has this task.`);
    // Guard against two people claiming at once.
    const { changes } = db.prepare(`UPDATE tasks SET assignee_id = ?,
      status = CASE status WHEN 'open' THEN 'in_progress' ELSE status END, updated_at = datetime('now')
      WHERE id = ? AND (assignee_id IS NULL OR assignee_id = ?)`).run(user.id, t.id, user.id);
    if (!changes) throw new HttpError(409, 'Someone else just took this task.');
    return decorate([loadTask(t.id)])[0];
  });

  r.post('/api/tasks/:id/release', ({ user, params }) => {
    const t = getVisibleTask(user, id(params.id, 'task'));
    if (!t.department_id) throw bad('Personal tasks cannot be released.');
    if (t.assignee_id !== user.id && user.role !== 'admin') throw forbidden('This task is not yours to release.');
    db.prepare(`UPDATE tasks SET assignee_id = NULL,
      status = CASE status WHEN 'in_progress' THEN 'open' ELSE status END, updated_at = datetime('now')
      WHERE id = ?`).run(t.id);
    return decorate([loadTask(t.id)])[0];
  });

  // --- skills, materials, jobs (catalog lists, admin-managed) --------------
  const catalogs = {
    skills: { fields: ['name'], order: 'name' },
    materials: { fields: ['name', 'unit'], order: 'name' },
    jobs: { fields: ['name', 'client', 'status'], order: "status = 'closed', name" },
  };
  for (const [table, cfg] of Object.entries(catalogs)) {
    r.get(`/api/${table}`, () => db.prepare(`SELECT * FROM ${table} ORDER BY ${cfg.order}`).all());
    r.post(`/api/${table}`, ({ user, body }) => {
      requireAdmin(user);
      const vals = cfg.fields.map((f) => (f === 'name'
        ? str(body.name, 'Name', { required: true, max: 200 })
        : f === 'status' ? oneOf(body.status ?? 'active', ['active', 'closed'], 'status')
          : str(body[f], f, { max: 200 }) ?? ''));
      try {
        const { lastInsertRowid } = db.prepare(
          `INSERT INTO ${table} (${cfg.fields.join(', ')}) VALUES (${cfg.fields.map(() => '?').join(', ')})`).run(...vals);
        return { status: 201, body: db.prepare(`SELECT * FROM ${table} WHERE id = ?`).get(lastInsertRowid) };
      } catch (e) {
        if (String(e.message).includes('UNIQUE')) throw bad('That name is already in the list.');
        throw e;
      }
    });
    r.patch(`/api/${table}/:id`, ({ user, params, body }) => {
      requireAdmin(user);
      const rid = id(params.id, 'id');
      if (!db.prepare(`SELECT 1 FROM ${table} WHERE id = ?`).get(rid)) throw notFound();
      for (const f of cfg.fields) {
        if (body[f] === undefined) continue;
        const v = f === 'status' ? oneOf(body.status, ['active', 'closed'], 'status')
          : str(body[f], f, { required: f === 'name', max: 200 });
        db.prepare(`UPDATE ${table} SET ${f} = ? WHERE id = ?`).run(v, rid);
      }
      return db.prepare(`SELECT * FROM ${table} WHERE id = ?`).get(rid);
    });
    r.del(`/api/${table}/:id`, ({ user, params }) => {
      requireAdmin(user);
      db.prepare(`DELETE FROM ${table} WHERE id = ?`).run(id(params.id, 'id'));
      return { ok: true };
    });
  }

  // --- request handling ----------------------------------------------------
  async function readBody(req) {
    if (req.method === 'GET' || req.method === 'HEAD') return {};
    const chunks = [];
    let size = 0;
    for await (const c of req) {
      size += c.length;
      if (size > 1e6) throw new HttpError(413, 'Request too large.');
      chunks.push(c);
    }
    if (!chunks.length) return {};
    try { return JSON.parse(Buffer.concat(chunks).toString('utf8')); } catch { throw bad('Body must be JSON.'); }
  }

  async function serveStatic(pathname, res) {
    let rel = normalize(decodeURIComponent(pathname)).replace(/^([/\\])+/, '');
    if (!rel || rel.endsWith('/')) rel += 'index.html';
    let file = join(PUBLIC_DIR, rel);
    if (!file.startsWith(PUBLIC_DIR)) { res.writeHead(403).end(); return; }
    let data;
    try { data = await readFile(file); } catch {
      // Unknown paths fall back to the app shell so client routes work.
      file = join(PUBLIC_DIR, 'index.html');
      data = await readFile(file);
    }
    res.writeHead(200, { 'Content-Type': MIME[extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
    res.end(data);
  }

  return async function handler(req, res) {
    const url = new URL(req.url, 'http://localhost');
    const send = (status, body) => {
      res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' });
      res.end(JSON.stringify(body));
    };
    try {
      if (!url.pathname.startsWith('/api/')) {
        if (req.method !== 'GET' && req.method !== 'HEAD') return send(404, { error: 'Not found.' });
        return await serveStatic(url.pathname, res);
      }
      const m = r.match(req.method, url.pathname);
      if (!m) return send(404, { error: 'Not found.' });
      if (m.methodNotAllowed) return send(405, { error: 'Method not allowed.' });
      // Cross-site write protection: browsers send Origin on POST/PATCH/DELETE.
      if (req.method !== 'GET' && req.headers.origin) {
        const host = req.headers['x-forwarded-host'] || req.headers.host;
        if (new URL(req.headers.origin).host !== host) return send(403, { error: 'Cross-site request blocked.' });
      }
      const user = userForToken(db, parseCookies(req.headers.cookie)[COOKIE]);
      if (m.route.auth === 'user' && !user) return send(401, { error: 'Please sign in.' });
      const body = await readBody(req);
      if (body === null || typeof body !== 'object' || Array.isArray(body)) throw bad('Body must be a JSON object.');
      const out = await m.route.handler({ req, res, user, body, params: m.params, query: url.searchParams });
      if (out && typeof out === 'object' && 'status' in out && 'body' in out) return send(out.status, out.body);
      return send(200, out ?? { ok: true });
    } catch (e) {
      if (e instanceof HttpError) return send(e.status, { error: e.message });
      console.error(e);
      return send(500, { error: 'Something went wrong on the server.' });
    }
  };
}
