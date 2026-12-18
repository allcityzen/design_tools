import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { openDb } from '../src/db.js';
import { createApp } from '../src/app.js';

let server;
let base;

before(async () => {
  server = createServer(createApp(openDb(':memory:')));
  await new Promise((r) => server.listen(0, r));
  base = `http://127.0.0.1:${server.address().port}`;
});
after(() => server.close());

// A tiny client that keeps its own session cookie.
function client() {
  let cookie = '';
  return async function call(method, path, body) {
    const res = await fetch(base + path, {
      method,
      headers: { 'Content-Type': 'application/json', ...(cookie ? { Cookie: cookie } : {}) },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    const set = res.headers.get('set-cookie');
    if (set) cookie = set.split(';')[0];
    const data = await res.json().catch(() => null);
    return { status: res.status, data };
  };
}

const admin = client();
const sam = client();
const lee = client();
const ids = {};

test('first person to sign up becomes admin, the rest are members', async () => {
  let r = await admin('POST', '/api/auth/register', { name: 'Jared', email: 'jared@example.com', password: 'password1' });
  assert.equal(r.status, 201);
  assert.equal(r.data.user.role, 'admin');
  r = await sam('POST', '/api/auth/register', { name: 'Sam', email: 'sam@example.com', password: 'password2' });
  assert.equal(r.data.user.role, 'member');
  ids.sam = r.data.user.id;
  r = await lee('POST', '/api/auth/register', { name: 'Lee', email: 'lee@example.com', password: 'password3' });
  ids.lee = r.data.user.id;
});

test('sign-in rules', async () => {
  const anon = client();
  assert.equal((await anon('GET', '/api/me')).status, 401);
  assert.equal((await anon('POST', '/api/auth/login', { email: 'sam@example.com', password: 'nope' })).status, 401);
  assert.equal((await anon('POST', '/api/auth/register', { name: 'X', email: 'SAM@example.com', password: 'password9' })).status, 400);
  const r = await anon('POST', '/api/auth/login', { email: 'Sam@Example.com', password: 'password2' });
  assert.equal(r.status, 200);
  assert.equal((await anon('GET', '/api/me')).data.user.name, 'Sam');
  await anon('POST', '/api/auth/logout');
  assert.equal((await anon('GET', '/api/me')).status, 401);
});

test('only admins create departments; people join them', async () => {
  assert.equal((await sam('POST', '/api/departments', { name: 'Shop' })).status, 403);
  let r = await admin('POST', '/api/departments', { name: 'Shop', description: 'Fabrication' });
  assert.equal(r.status, 201);
  ids.shop = r.data.id;
  r = await admin('POST', '/api/departments', { name: 'Design' });
  ids.design = r.data.id;
  assert.equal((await sam('POST', `/api/departments/${ids.shop}/members`, {})).status, 200);
  // Admin adds Lee to Design. A member cannot add someone else.
  assert.equal((await sam('POST', `/api/departments/${ids.design}/members`, { user_id: ids.lee })).status, 403);
  assert.equal((await admin('POST', `/api/departments/${ids.design}/members`, { user_id: ids.lee })).status, 200);
  const list = (await sam('GET', '/api/departments')).data;
  assert.deepEqual(list.map((d) => [d.name, d.is_member]), [['Design', false], ['Shop', true]]);
});

test('department tasks: visible to members, claimable once', async () => {
  let r = await admin('POST', '/api/tasks', { title: 'Cut stringers', department_id: ids.shop, priority: 'high' });
  assert.equal(r.status, 201);
  assert.equal(r.data.assignee_id, null);
  assert.equal(r.data.kind, 'department');
  ids.task = r.data.id;

  // Lee is not in Shop, so cannot see or claim it.
  assert.equal((await lee('GET', `/api/tasks?scope=department&department_id=${ids.shop}`)).status, 403);
  assert.equal((await lee('POST', `/api/tasks/${ids.task}/claim`)).status, 404);

  r = await sam('GET', `/api/tasks?scope=department&department_id=${ids.shop}&available=1`);
  assert.deepEqual(r.data.map((t) => t.title), ['Cut stringers']);

  r = await sam('POST', `/api/tasks/${ids.task}/claim`);
  assert.equal(r.data.assignee_name, 'Sam');
  assert.equal(r.data.status, 'in_progress');

  // Now it shows up in Sam's own list and is no longer available.
  r = await sam('GET', '/api/tasks?scope=mine');
  assert.deepEqual(r.data.map((t) => t.title), ['Cut stringers']);
  r = await sam('GET', `/api/tasks?scope=department&department_id=${ids.shop}&available=1`);
  assert.equal(r.data.length, 0);

  // Lee joins Shop but cannot take a task Sam already has.
  await lee('POST', `/api/departments/${ids.shop}/members`, {});
  r = await lee('POST', `/api/tasks/${ids.task}/claim`);
  assert.equal(r.status, 409);

  // Sam lets it go; it goes back to open.
  r = await sam('POST', `/api/tasks/${ids.task}/release`);
  assert.equal(r.data.assignee_id, null);
  assert.equal(r.data.status, 'open');
});

test('personal tasks are private to their owner', async () => {
  let r = await sam('POST', '/api/tasks', { title: 'Order safety glasses', due_date: '2027-01-05' });
  assert.equal(r.data.kind, 'personal');
  assert.equal(r.data.assignee_id, ids.sam);
  const pid = r.data.id;
  assert.equal((await lee('GET', `/api/tasks/${pid}`)).status, 404);
  assert.equal((await admin('GET', `/api/tasks/${pid}`)).status, 404);
  r = await sam('PATCH', `/api/tasks/${pid}`, { status: 'done' });
  assert.equal(r.data.status, 'done');
  assert.equal((await lee('DELETE', `/api/tasks/${pid}`)).status, 404);
  assert.equal((await sam('DELETE', `/api/tasks/${pid}`)).status, 200);
});

test('skills, materials and jobs attach to tasks', async () => {
  const weld = (await admin('POST', '/api/skills', { name: 'Welding' })).data;
  const cnc = (await admin('POST', '/api/skills', { name: 'CNC' })).data;
  const steel = (await admin('POST', '/api/materials', { name: 'Steel plate', unit: 'sheet' })).data;
  const job = (await admin('POST', '/api/jobs', { name: 'Smith residence stair', client: 'Smith' })).data;
  assert.equal((await sam('POST', '/api/skills', { name: 'Paint' })).status, 403);
  assert.equal((await admin('POST', '/api/skills', { name: 'welding' })).status, 400);

  let r = await sam('POST', '/api/tasks', {
    title: 'Weld landing frame', department_id: ids.shop, assign_to_me: true, job_id: job.id,
    skill_ids: [weld.id, cnc.id], materials: [{ material_id: steel.id, quantity: 3 }],
  });
  assert.equal(r.status, 201);
  assert.equal(r.data.job_name, 'Smith residence stair');
  assert.deepEqual(r.data.skills.map((s) => s.name), ['CNC', 'Welding']);
  assert.deepEqual(r.data.materials, [{ id: steel.id, name: 'Steel plate', unit: 'sheet', quantity: 3 }]);
  assert.equal(r.data.assignee_id, ids.sam);

  r = await sam('PATCH', `/api/tasks/${r.data.id}`, { skill_ids: [weld.id], materials: [] });
  assert.deepEqual(r.data.skills.map((s) => s.name), ['Welding']);
  assert.deepEqual(r.data.materials, []);

  assert.equal((await sam('POST', '/api/tasks', { title: 'x', job_id: 9999 })).status, 400);
});

test('validation and guards', async () => {
  assert.equal((await sam('POST', '/api/tasks', { title: '  ' })).status, 400);
  assert.equal((await sam('POST', '/api/tasks', { title: 'x', priority: 'urgent' })).status, 400);
  assert.equal((await sam('POST', '/api/tasks', { title: 'x', due_date: 'tomorrow' })).status, 400);
  assert.equal((await sam('GET', '/api/users')).status, 403);
  // Cannot demote the only admin.
  const me = (await admin('GET', '/api/me')).data.user;
  assert.equal((await admin('PATCH', `/api/users/${me.id}`, { role: 'member' })).status, 400);
  // Cross-site writes are refused.
  const res = await fetch(base + '/api/auth/logout', { method: 'POST', headers: { Origin: 'https://evil.example' } });
  assert.equal(res.status, 403);
});

test('serves the web app', async () => {
  const res = await fetch(base + '/');
  assert.equal(res.status, 200);
  assert.match(await res.text(), /Aczen Tasks/);
});
