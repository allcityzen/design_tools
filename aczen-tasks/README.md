# Aczen Tasks

A sign-in web app for running work by department.

- **Departments** each have their own task board. People join the departments they work in.
- **Department tasks** sit on the board as "ready to take" until someone takes one. Then it shows on that person's list. They can give it back.
- **Personal tasks** are private to the person who made them.
- **Jobs, skills and materials** are admin-managed lists. Any task can be linked to a job, the skills it needs, and the materials (with quantities) it uses.

The first person to create an account becomes the admin. Admins add departments, people, jobs, skills and materials, and can make other admins.

## Run it

Needs Node.js 22.13 or newer. There are no packages to install.

```sh
cd aczen-tasks
npm start            # http://localhost:3000
npm test             # API tests
```

Settings, all optional:

| Variable | Default | What it does |
| --- | --- | --- |
| `PORT` | `3000` | Port to listen on |
| `DB_PATH` | `data/aczen-tasks.db` | SQLite database file |
| `ALLOW_SIGNUP` | `true` | Set to `false` to stop open sign-up; admins can still add people |
| `SECURE_COOKIES` | `false` | Set to `true` when serving over HTTPS |

## How it's built

- `src/server.js` starts the HTTP server.
- `src/app.js` holds the JSON API and serves the web app.
- `src/db.js` has the SQLite schema (Node's built-in `node:sqlite`).
- `src/auth.js` handles password hashing (scrypt) and cookie sessions.
- `public/` is the web app: plain HTML, CSS and JavaScript, no build step.

### API

All routes are under `/api` and need a signed-in session unless noted.

| Route | What it does |
| --- | --- |
| `POST /auth/register`, `POST /auth/login`, `POST /auth/logout` | Account and session (no sign-in needed) |
| `GET /me`, `PATCH /me` | Current person; change name or password |
| `GET /departments` | All departments with member and open-task counts |
| `POST/PATCH/DELETE /departments/:id` | Admin only |
| `POST /departments/:id/members` | Join (or, as admin, add `user_id`) |
| `DELETE /departments/:id/members/:userId` | Leave (`me`) or, as admin, remove |
| `GET /tasks?scope=mine` | My personal tasks plus department tasks I've taken |
| `GET /tasks?scope=department&department_id=N[&available=1]` | A department's board |
| `POST /tasks`, `GET/PATCH/DELETE /tasks/:id` | Tasks, with `job_id`, `skill_ids` and `materials: [{material_id, quantity}]` |
| `POST /tasks/:id/claim`, `POST /tasks/:id/release` | Take or give back a department task |
| `GET/POST/PATCH/DELETE /jobs`, `/skills`, `/materials` | Lists; changes are admin only |
| `GET/POST /users`, `PATCH /users/:id` | Admin only |

## Next steps

- Deploy somewhere with a persistent disk (Fly.io, Render, Railway or a small VPS) and turn on `SECURE_COOKIES`.
- Match people's skills to tasks ("show me tasks I can do").
- Material totals per job, for ordering.
- Password reset by email.
