// Runs once, when the mongo container starts with an empty data volume (docker-entrypoint-initdb.d).
// Creates the login QualityService uses: readWrite on its own database only, never root.
// Same principle as the Postgres login roles (Database/Postgres/ROLES.md).

const dbName = process.env.MONGO_APP_DB;
const user = process.env.MONGO_APP_USER;
const pwd = process.env.MONGO_APP_PASSWORD;

if (!dbName || !user || !pwd) {
  throw new Error("MONGO_APP_DB, MONGO_APP_USER and MONGO_APP_PASSWORD must be set.");
}

db.getSiblingDB(dbName).createUser({
  user: user,
  pwd: pwd,
  roles: [{ role: "readWrite", db: dbName }]
});

print(`Created user '${user}' with readWrite on '${dbName}'.`);
