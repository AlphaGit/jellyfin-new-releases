-- Listen links (spec 013): each source entry keeps the addresses where its release can be heard, as a JSON array of
-- http/https strings. A Deezer entry's own address is a Deezer Listen link, so existing Deezer entries are filled now;
-- MusicBrainz entries start empty and the next Refresh fills them. No other column or row changes.

ALTER TABLE source_entry ADD COLUMN listen_links TEXT NOT NULL DEFAULT '[]';

UPDATE source_entry SET listen_links = json_array(url)
 WHERE source = 'deezer' AND (url LIKE 'https://%' OR url LIKE 'http://%');
