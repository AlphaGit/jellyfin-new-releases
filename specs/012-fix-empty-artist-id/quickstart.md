# Quickstart: validate spec 012

1. `PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet build --configuration Release && dotnet test`
   passes, including the new `LibraryScannerTests` cases (accent, look-alike hyphen, `&`/comma,
   `J.Rabbit`, MusicBrainz id, two items, healing keeps the key).
2. After deploying, run the Refresh task once, then on the server:
   `sqlite3 -readonly /var/lib/jellyfin/data/newreleases/newreleases.db "SELECT count(*) FROM library_artist WHERE jellyfin_id='00000000-0000-0000-0000-000000000000';"`
   returns `0`.
3. On the page, click the artist name next to an "Alex Ubago" release: the "Álex Ubago" page opens.
4. The Trans-Siberian Orchestra shows once, linked to the lowest-id Jellyfin item, and no artist key has a `#`.
