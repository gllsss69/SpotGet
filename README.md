# SpotGet

SpotGet turns Spotify links into useful track and collection details, then helps you download matching audio as MP3. It supports individual tracks, albums, and playlists, with an interface in English and Ukrainian.

## What you can do

- View track title, artist, album, duration, and cover art.
- Browse tracks in an album or playlist.
- Download a single track as an MP3 with embedded metadata and cover art.
- Download an album or playlist as a ZIP archive, with progress shown while tracks are processed.
- See which tracks could not be included in a collection archive.

## How it works

1. Paste a Spotify link for a track, album, or playlist.
2. SpotGet retrieves the available public metadata for that link.
3. For MP3 downloads, SpotGet searches YouTube separately for a matching audio recording.
4. Download the MP3 or, for a collection, receive the processed tracks in a ZIP archive.

Spotify metadata and audio matching are separate steps. A YouTube result may not be an exact match, and some recordings may not be available. If a collection is incomplete, the ZIP includes a report listing tracks that could not be downloaded.

## Independence and content rights

SpotGet is an independent project. It is not affiliated with, endorsed by, or sponsored by Spotify. Spotify and its trademarks belong to their respective owners.

SpotGet uses Spotify links to retrieve metadata; it does not download audio from Spotify. Audio for MP3 downloads is located through a separate YouTube search. Availability and accuracy depend on the results returned by that service.

Only download and use content you have the rights to access. You are responsible for complying with applicable terms and laws.

## Privacy note

SpotGet does not store visitor IDs or IP addresses. Submitted Spotify links are processed by SpotGet to retrieve metadata and locate audio matches. The top bar displays the cached GitHub repository star count fetched by the server.

