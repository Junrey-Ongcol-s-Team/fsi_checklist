CREATE TABLE IF NOT EXISTS users (
    id                 INTEGER PRIMARY KEY AUTOINCREMENT,
    last_name          TEXT    NOT NULL,
    first_name         TEXT    NOT NULL,
    email              TEXT    NOT NULL UNIQUE COLLATE NOCASE,
    contact_number     TEXT    NOT NULL,
    fire_station       TEXT    NOT NULL,
    password_hash      TEXT    NOT NULL,
    password_salt      TEXT    NOT NULL,
    firebase_uid       TEXT,
    is_email_verified  INTEGER NOT NULL DEFAULT 0,
    verified_at        TEXT,
    created_at         TEXT    NOT NULL,
    last_login_at      TEXT
);