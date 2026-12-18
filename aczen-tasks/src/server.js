import { createServer } from 'node:http';
import { openDb } from './db.js';
import { createApp } from './app.js';

const PORT = Number(process.env.PORT || 3000);
const DB_PATH = process.env.DB_PATH || 'data/aczen-tasks.db';
// Set ALLOW_SIGNUP=false once your team is in; admins can still add people.
const allowSignup = process.env.ALLOW_SIGNUP !== 'false';
// Set SECURE_COOKIES=true when the site is served over HTTPS.
const secureCookies = process.env.SECURE_COOKIES === 'true';

const db = openDb(DB_PATH);
const server = createServer(createApp(db, { allowSignup, secureCookies }));
server.listen(PORT, () => {
  console.log(`Aczen Tasks running at http://localhost:${PORT}  (db: ${DB_PATH})`);
});
