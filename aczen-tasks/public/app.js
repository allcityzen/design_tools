// Aczen Tasks web client. No build step: plain modules, hash routes.

const app = document.getElementById('app');
const state = { me: null, myDepts: [], depts: [], skills: [], materials: [], jobs: [], users: [] };

// ---------- utilities ----------
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

async function api(method, path, body) {
  const res = await fetch(path, {
    method,
    headers: body ? { 'Content-Type': 'application/json' } : {},
    body: body ? JSON.stringify(body) : undefined,
    credentials: 'same-origin',
  });
  const data = await res.json().catch(() => ({}));
  if (res.status === 401 && path !== '/api/auth/login') { state.me = null; renderAuth(); throw new Error(data.error || 'Please sign in.'); }
  if (!res.ok) throw new Error(data.error || `Request failed (${res.status}).`);
  return data;
}

let toastTimer;
function toast(msg, isErr = false) {
  const t = $('#toast');
  t.textContent = msg;
  t.className = 'show' + (isErr ? ' err' : '');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { t.className = ''; }, isErr ? 5000 : 2500);
}
const fail = (e) => toast(e.message, true);

const STATUS_LABEL = { open: 'To do', in_progress: 'In progress', done: 'Done' };
const PRIORITY_LABEL = { low: 'Low', normal: 'Normal', high: 'High' };
const today = () => new Date().toISOString().slice(0, 10);
function fmtDate(d) {
  if (!d) return '';
  const dt = new Date(d + 'T00:00:00');
  return dt.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: dt.getFullYear() === new Date().getFullYear() ? undefined : 'numeric' });
}

// ---------- boot ----------
async function boot() {
  try {
    const me = await fetch('/api/me', { credentials: 'same-origin' });
    if (me.status === 401) return renderAuth();
    const data = await me.json();
    state.me = data.user;
    await loadShared();
    route();
  } catch (e) {
    app.innerHTML = `<div class="main"><div class="empty"><h3>Aczen Tasks could not reach its server</h3><p>${esc(e.message)}</p><button class="btn primary" onclick="location.reload()">Try again</button></div></div>`;
  }
}

async function loadShared() {
  const [me, depts, skills, materials, jobs] = await Promise.all([
    api('GET', '/api/me'), api('GET', '/api/departments'), api('GET', '/api/skills'), api('GET', '/api/materials'), api('GET', '/api/jobs'),
  ]);
  state.me = me.user;
  state.depts = depts;
  state.myDepts = depts.filter((d) => d.is_member);
  Object.assign(state, { skills, materials, jobs });
  if (state.me.role === 'admin') state.users = await api('GET', '/api/users');
}

window.addEventListener('hashchange', () => { if (state.me) route(); });

// ---------- sign in / sign up ----------
async function renderAuth(mode) {
  let cfg = { signupOpen: true, firstUser: false };
  try { cfg = await (await fetch('/api/config')).json(); } catch { /* offline: show sign in */ }
  mode = mode || (cfg.firstUser ? 'register' : 'login');
  const reg = mode === 'register';
  app.innerHTML = `
    <div class="auth">
      <section class="auth-side">
        <div class="brand"><img src="/favicon.svg" alt=""> Aczen Tasks</div>
        <div>
          <h1>Pick up work.<br>Get it done.</h1>
          <p>Every department keeps its own board. Take what fits your skills, keep your own list, and see what's left.</p>
        </div>
        <div class="auth-tags" aria-hidden="true">
          <div class="tagline">Cut stringers for Smith stair</div>
          <div class="tagline">Revise landing detail</div>
          <div class="tagline">Order steel plate</div>
        </div>
      </section>
      <section class="auth-form">
        <div>
          <h2>${reg ? (cfg.firstUser ? 'Set up Aczen Tasks' : 'Create your account') : 'Sign in'}</h2>
          ${cfg.firstUser ? '<p class="muted">You\'re the first one here, so your account will be the admin.</p>' : ''}
        </div>
        <form id="auth-form" novalidate>
          ${reg ? '<label class="field">Name<input name="name" autocomplete="name" required></label>' : ''}
          <label class="field">Email<input name="email" type="email" autocomplete="email" required></label>
          <label class="field">Password<input name="password" type="password" autocomplete="${reg ? 'new-password' : 'current-password'}" required minlength="8"></label>
          ${reg ? '<p class="hint">At least 8 characters.</p>' : ''}
          <p class="error" id="auth-error"></p>
          <button class="btn primary" type="submit">${reg ? 'Create account' : 'Sign in'}</button>
        </form>
        ${cfg.firstUser ? '' : reg
          ? '<p class="auth-switch">Already have an account? <button type="button" data-mode="login">Sign in</button></p>'
          : (cfg.signupOpen ? '<p class="auth-switch">New here? <button type="button" data-mode="register">Create an account</button></p>' : '<p class="auth-switch">Need an account? Ask your admin to add you.</p>')}
      </section>
    </div>`;
  $('[data-mode]')?.addEventListener('click', (e) => renderAuth(e.target.dataset.mode));
  const form = $('#auth-form');
  form.querySelector('input').focus();
  form.addEventListener('submit', async (e) => {
    e.preventDefault();
    const body = Object.fromEntries(new FormData(form));
    const btn = form.querySelector('button[type=submit]');
    btn.disabled = true;
    try {
      await api('POST', reg ? '/api/auth/register' : '/api/auth/login', body);
      await loadShared();
      if (!location.hash || location.hash === '#') location.hash = '#/mine'; else route();
    } catch (err) {
      $('#auth-error').textContent = err.message;
      btn.disabled = false;
    }
  });
}

// ---------- shell ----------
function shell(active, content) {
  const deptLinks = state.myDepts.map((d) => `
    <a href="#/dept/${d.id}" ${active === 'dept:' + d.id ? 'aria-current="page"' : ''}>
      <span>${esc(d.name)}</span>
      ${d.available_count ? `<span class="count" title="${d.available_count} ready to pick up">${d.available_count}</span>` : ''}
    </a>`).join('');
  app.innerHTML = `
    <div class="shell" id="shell">
      <div class="mobile-bar">
        <div class="brand"><img src="/favicon.svg" alt="" width="24" height="24"> Aczen Tasks</div>
        <button class="btn quiet" id="nav-toggle" aria-expanded="false" aria-controls="sidebar">Menu</button>
      </div>
      <nav class="sidebar" id="sidebar" aria-label="Main">
        <div class="brand"><img src="/favicon.svg" alt=""> Aczen Tasks</div>
        <div class="nav">
          <a href="#/mine" ${active === 'mine' ? 'aria-current="page"' : ''}><span>My tasks</span></a>
        </div>
        <div class="nav">
          <div class="nav-head">My departments</div>
          ${deptLinks || '<p class="muted" style="padding:0 0.6rem;margin:0;font-size:0.9rem">You\'re not in a department yet.</p>'}
          <a href="#/departments" ${active === 'departments' ? 'aria-current="page"' : ''}><span>All departments</span></a>
        </div>
        ${state.me.role === 'admin' ? `
        <div class="nav">
          <div class="nav-head">Admin</div>
          <a href="#/admin/people" ${active === 'people' ? 'aria-current="page"' : ''}><span>People</span></a>
          <a href="#/admin/lists" ${active === 'lists' ? 'aria-current="page"' : ''}><span>Jobs, skills and materials</span></a>
        </div>` : ''}
        <div class="me">
          <div><strong>${esc(state.me.name)}</strong><br><span class="muted">${esc(state.me.email)}</span></div>
          <button class="btn quiet small" id="sign-out">Sign out</button>
        </div>
      </nav>
      <main class="main" id="main">${content}</main>
    </div>`;
  $('#sign-out').addEventListener('click', async () => {
    await api('POST', '/api/auth/logout').catch(() => {});
    state.me = null;
    location.hash = '';
    renderAuth('login');
  });
  $('#nav-toggle').addEventListener('click', (e) => {
    const open = $('#shell').classList.toggle('nav-open');
    e.target.setAttribute('aria-expanded', String(open));
  });
}

function route() {
  closeDrawer();
  const h = location.hash.replace(/^#\/?/, '');
  const [a, b] = h.split('/');
  if (a === 'dept' && b) return viewDept(Number(b));
  if (a === 'departments') return viewDirectory();
  if (a === 'admin' && state.me.role === 'admin') return b === 'lists' ? viewLists() : viewPeople();
  return viewMine();
}

// ---------- task rows ----------
function taskRow(t, { context }) {
  const mine = t.assignee_id === state.me.id;
  const available = t.kind === 'department' && !t.assignee_id && t.status !== 'done';
  const late = t.due_date && t.status !== 'done' && t.due_date < today();
  const cls = ['task', t.status === 'done' ? 'done' : available ? 'available' : mine ? 'mine' : ''].join(' ');
  const meta = [];
  if (context === 'mine') meta.push(t.kind === 'personal' ? '<span>Personal</span>' : `<span>${esc(t.department_name)}</span>`);
  if (context === 'dept' && t.assignee_name && !available) meta.push(`<span>${mine ? 'You have this' : esc(t.assignee_name)}</span>`);
  if (t.status === 'in_progress') meta.push('<span>In progress</span>');
  if (t.priority === 'high') meta.push('<span class="hot">High priority</span>');
  if (t.due_date) meta.push(`<span class="${late ? 'late' : ''}">${late ? 'Overdue, was due' : 'Due'} ${fmtDate(t.due_date)}</span>`);
  if (t.job_name) meta.push(`<span>Job: ${esc(t.job_name)}</span>`);
  const chips = t.skills.map((s) => `<span class="chip">${esc(s.name)}</span>`).join(' ');
  let action = '';
  if (available) action = `<button class="btn take small" data-claim="${t.id}">Take it</button>`;
  return `
    <li class="${cls}" data-id="${t.id}">
      <span class="edge" aria-hidden="true"></span>
      <div style="display:flex;gap:0.8rem;align-items:center;min-width:0">
        ${(mine || t.kind === 'personal') ? `<button class="check" data-toggle="${t.id}" aria-pressed="${t.status === 'done'}" aria-label="Mark ${esc(t.title)} ${t.status === 'done' ? 'not done' : 'done'}"></button>` : ''}
        <div class="body" data-open="${t.id}">
          <button class="title" data-open="${t.id}">${esc(t.title)}</button>
          ${meta.length || chips ? `<div class="meta">${meta.join('')}${chips ? `<span>${chips}</span>` : ''}</div>` : ''}
        </div>
      </div>
      <div class="actions">${action}</div>
    </li>`;
}

function bindTaskList(root, tasks, refresh) {
  root.addEventListener('click', async (e) => {
    const claim = e.target.closest('[data-claim]');
    const toggle = e.target.closest('[data-toggle]');
    const open = e.target.closest('[data-open]');
    try {
      if (claim) {
        claim.disabled = true;
        await api('POST', `/api/tasks/${claim.dataset.claim}/claim`);
        toast('Task is yours. It\'s on My tasks.');
        await refreshCounts();
        return refresh();
      }
      if (toggle) {
        const t = tasks.find((x) => x.id === Number(toggle.dataset.toggle));
        await api('PATCH', `/api/tasks/${t.id}`, { status: t.status === 'done' ? (t.kind === 'department' ? 'in_progress' : 'open') : 'done' });
        return refresh();
      }
      if (open) {
        const t = tasks.find((x) => x.id === Number(open.dataset.open));
        openTask(t, refresh);
      }
    } catch (err) { fail(err); refresh(); }
  });
}

async function refreshCounts() {
  state.depts = await api('GET', '/api/departments');
  state.myDepts = state.depts.filter((d) => d.is_member);
}

function groupTasks(tasks, order = ['in_progress', 'open', 'done']) {
  return order.map((s) => ({ status: s, items: tasks.filter((t) => t.status === s) })).filter((g) => g.items.length);
}

// ---------- My tasks ----------
async function viewMine() {
  shell('mine', `
    <div class="page-head">
      <div><h1>My tasks</h1><p>Your own to-dos and the department tasks you've taken.</p></div>
      <button class="btn primary" id="new-task">New task</button>
    </div>
    <form class="quick-add" id="quick-add">
      <label class="sr-only" for="qa">Add a personal task</label>
      <input id="qa" placeholder="Add a personal task and press Enter" autocomplete="off" maxlength="200">
      <button class="btn" type="submit">Add</button>
    </form>
    <div class="tabs" role="tablist">
      <button role="tab" data-filter="active" aria-selected="true">Active</button>
      <button role="tab" data-filter="done" aria-selected="false">Done</button>
      <button role="tab" data-filter="all" aria-selected="false">All</button>
    </div>
    <div id="list"></div>`);
  let filter = 'active';
  let tasks = [];
  const listEl = $('#list');
  const refresh = async () => {
    tasks = await api('GET', '/api/tasks?scope=mine');
    const shown = tasks.filter((t) => filter === 'all' || (filter === 'done' ? t.status === 'done' : t.status !== 'done'));
    if (!shown.length) {
      listEl.innerHTML = filter === 'done'
        ? '<div class="empty"><h3>Nothing finished yet</h3><p>Tick a task off and it shows up here.</p></div>'
        : `<div class="empty"><h3>Your list is clear</h3><p>Add a personal task above, or take one from a department.</p>
           <a class="btn" href="${state.myDepts[0] ? '#/dept/' + state.myDepts[0].id : '#/departments'}">${state.myDepts[0] ? 'Browse ' + esc(state.myDepts[0].name) : 'Find a department'}</a></div>`;
      return;
    }
    listEl.innerHTML = groupTasks(shown).map((g) => `
      <h2 class="group-title">${STATUS_LABEL[g.status]} <span class="muted">${g.items.length}</span></h2>
      <ul class="tasks">${g.items.map((t) => taskRow(t, { context: 'mine' })).join('')}</ul>`).join('');
  };
  bindTaskList(listEl, { find: (fn) => tasks.find(fn) }, refresh);
  $$('[data-filter]').forEach((b) => b.addEventListener('click', () => {
    filter = b.dataset.filter;
    $$('[data-filter]').forEach((x) => x.setAttribute('aria-selected', String(x === b)));
    refresh().catch(fail);
  }));
  $('#quick-add').addEventListener('submit', async (e) => {
    e.preventDefault();
    const input = $('#qa');
    if (!input.value.trim()) return;
    try {
      await api('POST', '/api/tasks', { title: input.value });
      input.value = '';
      await refresh();
    } catch (err) { fail(err); }
  });
  $('#new-task').addEventListener('click', () => openTask(null, refresh, {}));
  await refresh().catch(fail);
}

// ---------- Department board ----------
async function viewDept(deptId) {
  const dept = state.depts.find((d) => d.id === deptId);
  if (!dept) { shell('', '<div class="empty"><h3>Department not found</h3><p>It may have been removed.</p><a class="btn" href="#/departments">See all departments</a></div>'); return; }
  const canSee = dept.is_member || state.me.role === 'admin';
  shell('dept:' + deptId, `
    <div class="page-head">
      <div><h1>${esc(dept.name)}</h1>${dept.description ? `<p>${esc(dept.description)}</p>` : ''}</div>
      <div style="display:flex;gap:0.5rem">
        ${dept.is_member ? '<button class="btn quiet" id="leave">Leave department</button>' : '<button class="btn" id="join">Join department</button>'}
        ${canSee ? '<button class="btn primary" id="new-task">Add task</button>' : ''}
      </div>
    </div>
    ${canSee ? `
    <div class="tabs" role="tablist">
      <button role="tab" data-filter="available" aria-selected="true">Ready to take</button>
      <button role="tab" data-filter="taken" aria-selected="false">Taken</button>
      <button role="tab" data-filter="done" aria-selected="false">Done</button>
    </div>
    <div id="list"></div>` : '<div class="empty"><h3>Join to see this board</h3><p>Department tasks are visible to the people in that department.</p></div>'}`);

  $('#join')?.addEventListener('click', async () => {
    try { await api('POST', `/api/departments/${deptId}/members`, {}); await refreshCounts(); toast(`You joined ${dept.name}.`); route(); } catch (e) { fail(e); }
  });
  $('#leave')?.addEventListener('click', async () => {
    try { await api('DELETE', `/api/departments/${deptId}/members/me`); await refreshCounts(); toast(`You left ${dept.name}.`); route(); } catch (e) { fail(e); }
  });
  if (!canSee) return;

  let filter = 'available';
  let tasks = [];
  const listEl = $('#list');
  const refresh = async () => {
    tasks = await api('GET', `/api/tasks?scope=department&department_id=${deptId}`);
    const shown = tasks.filter((t) => (filter === 'available' ? !t.assignee_id && t.status !== 'done'
      : filter === 'taken' ? t.assignee_id && t.status !== 'done' : t.status === 'done'));
    const empty = {
      available: ['Nothing waiting', 'Every task here has someone on it. Add a task if there\'s more to do.'],
      taken: ['No one has taken a task yet', 'Tasks people take show up here until they\'re done.'],
      done: ['Nothing finished yet', 'Completed tasks from this department show up here.'],
    }[filter];
    listEl.innerHTML = shown.length
      ? `<ul class="tasks">${shown.map((t) => taskRow(t, { context: 'dept' })).join('')}</ul>`
      : `<div class="empty"><h3>${empty[0]}</h3><p>${empty[1]}</p></div>`;
  };
  bindTaskList(listEl, { find: (fn) => tasks.find(fn) }, refresh);
  $$('[data-filter]').forEach((b) => b.addEventListener('click', () => {
    filter = b.dataset.filter;
    $$('[data-filter]').forEach((x) => x.setAttribute('aria-selected', String(x === b)));
    refresh().catch(fail);
  }));
  $('#new-task').addEventListener('click', () => openTask(null, async () => { await refreshCounts(); await refresh(); }, { department_id: deptId }));
  await refresh().catch(fail);
}

// ---------- All departments ----------
async function viewDirectory() {
  await refreshCounts();
  const isAdmin = state.me.role === 'admin';
  shell('departments', `
    <div class="page-head">
      <div><h1>Departments</h1><p>Join the departments you work in to see and take their tasks.</p></div>
    </div>
    ${isAdmin ? `
    <form class="box" id="new-dept" style="margin-bottom:1rem">
      <h3>Add a department</h3>
      <div class="row2">
        <label class="field">Name<input name="name" required maxlength="100" placeholder="Fabrication"></label>
        <label class="field">What it does<input name="description" maxlength="300" placeholder="Cutting, welding and assembly"></label>
      </div>
      <div><button class="btn primary" type="submit">Add department</button></div>
    </form>` : ''}
    <div class="dept-list">
      ${state.depts.length ? state.depts.map((d) => `
        <div class="dept-row">
          <div><h3><a href="#/dept/${d.id}" style="color:inherit">${esc(d.name)}</a></h3>${d.description ? `<p>${esc(d.description)}</p>` : ''}</div>
          <div class="nums">${d.member_count} ${d.member_count === 1 ? 'person' : 'people'}<br>${d.available_count} ready to take</div>
          <div style="display:flex;gap:0.4rem">
            ${d.is_member ? `<button class="btn quiet small" data-leave="${d.id}">Leave</button>` : `<button class="btn small" data-join="${d.id}">Join</button>`}
            ${isAdmin ? `<button class="btn quiet small" data-rename="${d.id}">Rename</button><button class="btn danger small" data-del="${d.id}">Delete</button>` : ''}
          </div>
        </div>`).join('')
      : `<div class="empty"><h3>No departments yet</h3><p>${isAdmin ? 'Add your first department above.' : 'An admin needs to add departments.'}</p></div>`}
    </div>`);
  $('#new-dept')?.addEventListener('submit', async (e) => {
    e.preventDefault();
    try { await api('POST', '/api/departments', Object.fromEntries(new FormData(e.target))); toast('Department added.'); viewDirectory(); } catch (err) { fail(err); }
  });
  $('.dept-list').addEventListener('click', async (e) => {
    const b = e.target.closest('button');
    if (!b) return;
    try {
      if (b.dataset.join) await api('POST', `/api/departments/${b.dataset.join}/members`, {});
      if (b.dataset.leave) await api('DELETE', `/api/departments/${b.dataset.leave}/members/me`);
      if (b.dataset.rename) {
        const d = state.depts.find((x) => x.id === Number(b.dataset.rename));
        const name = prompt('New name for this department', d.name);
        if (!name) return;
        await api('PATCH', `/api/departments/${d.id}`, { name });
      }
      if (b.dataset.del) {
        const d = state.depts.find((x) => x.id === Number(b.dataset.del));
        if (!confirm(`Delete ${d.name}? Its tasks are deleted too.`)) return;
        await api('DELETE', `/api/departments/${d.id}`);
      }
      viewDirectory();
    } catch (err) { fail(err); }
  });
}

// ---------- Task drawer ----------
function closeDrawer() {
  $('.scrim')?.remove();
  $('.drawer')?.remove();
  document.removeEventListener('keydown', escClose);
}
function escClose(e) { if (e.key === 'Escape') closeDrawer(); }

function openTask(task, onChange, preset = {}) {
  closeDrawer();
  const isNew = !task;
  const t = task || { title: '', description: '', status: 'open', priority: 'normal', due_date: '', job_id: null, skills: [], materials: [], department_id: preset.department_id ?? null, kind: preset.department_id ? 'department' : 'personal' };
  const mine = t.assignee_id === state.me.id;
  const canDelete = !isNew && (t.created_by === state.me.id || state.me.role === 'admin');
  const whereOptions = [`<option value="">Personal (only you see it)</option>`]
    .concat((state.me.role === 'admin' ? state.depts : state.myDepts).map((d) => `<option value="${d.id}" ${t.department_id === d.id ? 'selected' : ''}>${esc(d.name)}</option>`)).join('');
  const skillSet = new Set(t.skills.map((s) => s.id));
  const jobs = state.jobs.filter((j) => j.status === 'active' || j.id === t.job_id);

  const scrim = document.createElement('div');
  scrim.className = 'scrim';
  scrim.addEventListener('click', closeDrawer);
  const d = document.createElement('aside');
  d.className = 'drawer';
  d.setAttribute('role', 'dialog');
  d.setAttribute('aria-modal', 'true');
  d.setAttribute('aria-label', isNew ? 'New task' : 'Task details');
  d.innerHTML = `
    <div class="drawer-head">
      <span class="where">${isNew ? 'New task' : t.kind === 'personal' ? 'Personal task' : esc(t.department_name)}</span>
      <button class="btn quiet small" id="close">Close</button>
    </div>
    <form class="drawer-body" id="task-form" novalidate>
      <label class="field">Task<input name="title" required maxlength="200" value="${esc(t.title)}" placeholder="What needs doing?"></label>
      ${isNew ? `<label class="field">Where it goes<select name="department_id">${whereOptions}</select></label>
        <label style="display:flex;gap:0.5rem;align-items:center" id="assign-wrap" ${t.department_id ? '' : 'hidden'}><input type="checkbox" name="assign_to_me"> I'll take it myself</label>` : ''}
      ${!isNew && t.kind === 'department' ? `
        <div class="who ${t.assignee_id ? '' : 'open'}">
          <span>${t.assignee_id ? (mine ? '<strong>You</strong> have this task' : `<strong>${esc(t.assignee_name)}</strong> has this task`) : 'No one has taken this yet'}</span>
          ${!t.assignee_id ? `<button type="button" class="btn take small" id="claim">Take it</button>`
            : (mine || state.me.role === 'admin') ? `<button type="button" class="btn small" id="release">${mine ? 'Give it back' : 'Unassign'}</button>` : ''}
        </div>` : ''}
      <div class="row2">
        <label class="field">Status<select name="status">${Object.entries(STATUS_LABEL).map(([k, v]) => `<option value="${k}" ${t.status === k ? 'selected' : ''}>${v}</option>`).join('')}</select></label>
        <label class="field">Priority<select name="priority">${Object.entries(PRIORITY_LABEL).map(([k, v]) => `<option value="${k}" ${t.priority === k ? 'selected' : ''}>${v}</option>`).join('')}</select></label>
      </div>
      <div class="row2">
        <label class="field">Due<input type="date" name="due_date" value="${esc(t.due_date || '')}"></label>
        <label class="field">Job<select name="job_id"><option value="">No job</option>${jobs.map((j) => `<option value="${j.id}" ${t.job_id === j.id ? 'selected' : ''}>${esc(j.name)}${j.client ? ' (' + esc(j.client) + ')' : ''}</option>`).join('')}</select></label>
      </div>
      <label class="field">Notes<textarea name="description" maxlength="10000" placeholder="Details, measurements, links">${esc(t.description)}</textarea></label>
      <fieldset>
        <legend>Skills needed</legend>
        ${state.skills.length ? `<div class="pick">${state.skills.map((s) => `<label><input type="checkbox" name="skill" value="${s.id}" ${skillSet.has(s.id) ? 'checked' : ''}>${esc(s.name)}</label>`).join('')}</div>`
          : `<p class="hint">No skills set up yet.${state.me.role === 'admin' ? ' Add them under Jobs, skills and materials.' : ''}</p>`}
      </fieldset>
      <fieldset>
        <legend>Materials</legend>
        <div id="mats"></div>
        ${state.materials.length ? '<button type="button" class="btn quiet small" id="add-mat">Add material</button>'
          : `<p class="hint">No materials set up yet.${state.me.role === 'admin' ? ' Add them under Jobs, skills and materials.' : ''}</p>`}
      </fieldset>
      ${!isNew ? `<p class="hint">Added by ${esc(t.created_by_name)} on ${fmtDate(t.created_at.slice(0, 10))}</p>` : ''}
      <p class="error" id="task-error"></p>
    </form>
    <div class="drawer-foot">
      <div>${canDelete ? '<button class="btn danger" id="delete">Delete</button>' : ''}</div>
      <div style="display:flex;gap:0.5rem"><button class="btn quiet" id="cancel">Cancel</button><button class="btn primary" id="save">${isNew ? 'Add task' : 'Save changes'}</button></div>
    </div>`;
  document.body.append(scrim, d);
  document.addEventListener('keydown', escClose);
  d.querySelector('[name=title]').focus();

  const matsEl = $('#mats', d);
  const matRow = (m = {}) => {
    const row = document.createElement('div');
    row.className = 'mat-row';
    row.innerHTML = `
      <select class="inline" aria-label="Material">${state.materials.map((x) => `<option value="${x.id}" ${m.id === x.id ? 'selected' : ''}>${esc(x.name)}${x.unit ? ' (' + esc(x.unit) + ')' : ''}</option>`).join('')}</select>
      <input class="inline" type="number" min="0.01" step="any" value="${m.quantity ?? 1}" aria-label="Quantity">
      <button type="button" class="btn quiet small" aria-label="Remove material">Remove</button>`;
    row.querySelector('button').addEventListener('click', () => row.remove());
    matsEl.append(row);
  };
  t.materials.forEach(matRow);
  $('#add-mat', d)?.addEventListener('click', () => matRow());
  $('[name=department_id]', d)?.addEventListener('change', (e) => { $('#assign-wrap', d).hidden = !e.target.value; });

  const done = async (msg) => { closeDrawer(); if (msg) toast(msg); await onChange?.(); };
  const errEl = $('#task-error', d);
  $('#close', d).addEventListener('click', closeDrawer);
  $('#cancel', d).addEventListener('click', closeDrawer);
  $('#claim', d)?.addEventListener('click', async () => {
    try { await api('POST', `/api/tasks/${t.id}/claim`); await refreshCounts(); done('Task is yours. It\'s on My tasks.'); } catch (e) { errEl.textContent = e.message; }
  });
  $('#release', d)?.addEventListener('click', async () => {
    try { await api('POST', `/api/tasks/${t.id}/release`); await refreshCounts(); done('Task is back on the department board.'); } catch (e) { errEl.textContent = e.message; }
  });
  $('#delete', d)?.addEventListener('click', async () => {
    if (!confirm(`Delete "${t.title}"? This can't be undone.`)) return;
    try { await api('DELETE', `/api/tasks/${t.id}`); await refreshCounts(); done('Task deleted.'); } catch (e) { errEl.textContent = e.message; }
  });
  const save = async () => {
    const f = $('#task-form', d);
    const fd = new FormData(f);
    const body = {
      title: fd.get('title'),
      description: fd.get('description'),
      status: fd.get('status'),
      priority: fd.get('priority'),
      due_date: fd.get('due_date') || null,
      job_id: fd.get('job_id') ? Number(fd.get('job_id')) : null,
      skill_ids: fd.getAll('skill').map(Number),
      materials: $$('.mat-row', d).map((r) => ({ material_id: Number(r.querySelector('select').value), quantity: Number(r.querySelector('input').value) })),
    };
    if (!body.title.trim()) { errEl.textContent = 'Give the task a name.'; return; }
    try {
      if (isNew) {
        body.department_id = fd.get('department_id') ? Number(fd.get('department_id')) : null;
        body.assign_to_me = fd.get('assign_to_me') === 'on';
        const created = await api('POST', '/api/tasks', body);
        if (body.status !== 'open' && body.status !== created.status) await api('PATCH', `/api/tasks/${created.id}`, { status: body.status });
        await refreshCounts();
        await done('Task added.');
      } else {
        await api('PATCH', `/api/tasks/${t.id}`, body);
        await done('Changes saved.');
      }
    } catch (e) { errEl.textContent = e.message; }
  };
  $('#save', d).addEventListener('click', save);
  $('#task-form', d).addEventListener('submit', (e) => { e.preventDefault(); save(); });
}

// ---------- Admin: people ----------
async function viewPeople() {
  state.users = await api('GET', '/api/users');
  const deptName = (id) => state.depts.find((d) => d.id === id)?.name || '';
  shell('people', `
    <div class="page-head"><div><h1>People</h1><p>Add people, make admins, and put people in departments.</p></div></div>
    <form class="box" id="new-user" style="margin-bottom:1rem">
      <h3>Add a person</h3>
      <p>They sign in with this email and password, and can change the password later.</p>
      <div class="row2">
        <label class="field">Name<input name="name" required maxlength="100"></label>
        <label class="field">Email<input name="email" type="email" required></label>
      </div>
      <div class="row2">
        <label class="field">Starting password<input name="password" type="text" minlength="8" required autocomplete="off"></label>
        <label class="field">Role<select name="role"><option value="member">Member</option><option value="admin">Admin</option></select></label>
      </div>
      <div><button class="btn primary" type="submit">Add person</button></div>
    </form>
    <div class="table-wrap"><table class="people">
      <thead><tr><th>Name</th><th>Role</th><th>Departments</th></tr></thead>
      <tbody>${state.users.map((u) => `
        <tr>
          <td><strong>${esc(u.name)}</strong><br><span class="muted">${esc(u.email)}</span></td>
          <td><select class="inline" data-role="${u.id}" aria-label="Role for ${esc(u.name)}">
            <option value="member" ${u.role === 'member' ? 'selected' : ''}>Member</option>
            <option value="admin" ${u.role === 'admin' ? 'selected' : ''}>Admin</option></select></td>
          <td>
            <div class="pick">${u.department_ids.map((id) => `<label>${esc(deptName(id))} <button type="button" class="btn quiet small" style="padding:0 0.2rem" data-remove="${u.id}:${id}" aria-label="Remove ${esc(u.name)} from ${esc(deptName(id))}">×</button></label>`).join('')}</div>
            ${state.depts.some((d) => !u.department_ids.includes(d.id)) ? `<select class="inline" data-add="${u.id}" style="margin-top:0.4rem;max-width:220px" aria-label="Add ${esc(u.name)} to a department">
              <option value="">Add to department</option>${state.depts.filter((d) => !u.department_ids.includes(d.id)).map((d) => `<option value="${d.id}">${esc(d.name)}</option>`).join('')}</select>` : ''}
          </td>
        </tr>`).join('')}</tbody>
    </table></div>`);
  $('#new-user').addEventListener('submit', async (e) => {
    e.preventDefault();
    try { await api('POST', '/api/users', Object.fromEntries(new FormData(e.target))); toast('Person added.'); viewPeople(); } catch (err) { fail(err); }
  });
  const table = $('table.people');
  table.addEventListener('change', async (e) => {
    try {
      if (e.target.dataset.role) await api('PATCH', `/api/users/${e.target.dataset.role}`, { role: e.target.value });
      if (e.target.dataset.add && e.target.value) await api('POST', `/api/departments/${e.target.value}/members`, { user_id: Number(e.target.dataset.add) });
      await refreshCounts();
      viewPeople();
    } catch (err) { fail(err); viewPeople(); }
  });
  table.addEventListener('click', async (e) => {
    const b = e.target.closest('[data-remove]');
    if (!b) return;
    const [uid, did] = b.dataset.remove.split(':');
    try { await api('DELETE', `/api/departments/${did}/members/${uid}`); await refreshCounts(); viewPeople(); } catch (err) { fail(err); }
  });
}

// ---------- Admin: jobs, skills, materials ----------
async function viewLists() {
  const [skills, materials, jobs] = await Promise.all([api('GET', '/api/skills'), api('GET', '/api/materials'), api('GET', '/api/jobs')]);
  Object.assign(state, { skills, materials, jobs });
  const list = (items, kind, label) => items.length
    ? `<ul>${items.map((x) => `<li><span>${label(x)}</span><button class="btn quiet small" data-del="${kind}:${x.id}" aria-label="Delete ${esc(x.name)}">Delete</button></li>`).join('')}</ul>`
    : '<p class="muted">None yet.</p>';
  shell('lists', `
    <div class="page-head"><div><h1>Jobs, skills and materials</h1><p>These lists are what people choose from when they fill in a task.</p></div></div>
    <div class="admin-grid">
      <section class="box">
        <h2>Jobs</h2>
        <p>The project a task belongs to.</p>
        <form data-kind="jobs"><input class="inline" name="name" placeholder="Smith residence stair" required aria-label="Job name"><input class="inline" name="client" placeholder="Client" aria-label="Client"><button class="btn primary small">Add job</button></form>
        ${jobs.length ? `<ul>${jobs.map((j) => `<li><span>${esc(j.name)}${j.client ? ` <span class="muted">${esc(j.client)}</span>` : ''}${j.status === 'closed' ? ' <span class="chip">Closed</span>' : ''}</span>
          <span><button class="btn quiet small" data-close="${j.id}:${j.status === 'closed' ? 'active' : 'closed'}">${j.status === 'closed' ? 'Reopen' : 'Close'}</button><button class="btn quiet small" data-del="jobs:${j.id}" aria-label="Delete ${esc(j.name)}">Delete</button></span></li>`).join('')}</ul>` : '<p class="muted">None yet.</p>'}
      </section>
      <section class="box">
        <h2>Skills</h2>
        <p>What someone needs to know to do a task.</p>
        <form data-kind="skills"><input class="inline" name="name" placeholder="Welding" required aria-label="Skill name"><button class="btn primary small">Add skill</button></form>
        ${list(skills, 'skills', (s) => esc(s.name))}
      </section>
      <section class="box">
        <h2>Materials</h2>
        <p>What a task uses up.</p>
        <form data-kind="materials"><input class="inline" name="name" placeholder="Steel plate" required aria-label="Material name"><input class="inline" name="unit" placeholder="Unit, like sheet" aria-label="Unit" style="flex-basis:90px"><button class="btn primary small">Add material</button></form>
        ${list(materials, 'materials', (m) => `${esc(m.name)}${m.unit ? ` <span class="muted">per ${esc(m.unit)}</span>` : ''}`)}
      </section>
    </div>`);
  $$('form[data-kind]').forEach((f) => f.addEventListener('submit', async (e) => {
    e.preventDefault();
    try { await api('POST', `/api/${f.dataset.kind}`, Object.fromEntries(new FormData(f))); viewLists(); } catch (err) { fail(err); }
  }));
  $('#main').addEventListener('click', async (e) => {
    const del = e.target.closest('[data-del]');
    const close = e.target.closest('[data-close]');
    try {
      if (del) {
        const [kind, id] = del.dataset.del.split(':');
        if (!confirm('Delete this? Tasks that use it keep working, but lose the link.')) return;
        await api('DELETE', `/api/${kind}/${id}`);
        viewLists();
      }
      if (close) {
        const [id, status] = close.dataset.close.split(':');
        await api('PATCH', `/api/jobs/${id}`, { status });
        viewLists();
      }
    } catch (err) { fail(err); }
  });
}

boot();
