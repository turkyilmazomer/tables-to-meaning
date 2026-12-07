-- A full-text table: virtual tables are not supported.
CREATE TABLE Note (NoteId INTEGER PRIMARY KEY, Body TEXT);
CREATE VIRTUAL TABLE NoteSearch USING fts5(Body);
