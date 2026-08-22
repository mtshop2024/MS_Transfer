CREATE TABLE devices (
  device_id TEXT PRIMARY KEY,
  computer_name TEXT NOT NULL,
  receiver_token_hash TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL
);

CREATE TABLE pairings (
  id TEXT PRIMARY KEY,
  device_id TEXT NOT NULL,
  token_hash TEXT NOT NULL UNIQUE,
  status TEXT NOT NULL CHECK(status IN ('Pending', 'Claimed')),
  expires_at TEXT NOT NULL,
  created_at TEXT NOT NULL,
  FOREIGN KEY(device_id) REFERENCES devices(device_id)
);

CREATE INDEX ix_pairings_token ON pairings(token_hash);

CREATE TABLE senders (
  token_hash TEXT PRIMARY KEY,
  device_id TEXT NOT NULL,
  iphone_name TEXT,
  expires_at TEXT NOT NULL,
  created_at TEXT NOT NULL,
  FOREIGN KEY(device_id) REFERENCES devices(device_id)
);

CREATE TABLE files (
  id TEXT PRIMARY KEY,
  device_id TEXT NOT NULL,
  original_name TEXT NOT NULL,
  object_key TEXT NOT NULL UNIQUE,
  content_type TEXT NOT NULL,
  size INTEGER NOT NULL,
  uploaded_at TEXT NOT NULL,
  FOREIGN KEY(device_id) REFERENCES devices(device_id)
);

CREATE INDEX ix_files_device_uploaded ON files(device_id, uploaded_at DESC);

