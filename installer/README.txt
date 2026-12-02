ThumbGen 1.5.0
==============

Run ThumbGen-1.5.0-Setup.exe, or unzip the .zip anywhere (for example C:\ThumbGen) and run ThumbGen.exe.
Settings, profiles, templates and layouts are created next to ThumbGen.exe on first start.

Requirements
- Windows 10 or 11
- .NET Framework 4.8 (built into current Windows)
- For WebP images: Windows "Webp Image Extensions" (preinstalled on most Windows 10/11 PCs)

What's new in 1.5.0
- Runs on .NET 4.8 with TLS 1.2/1.3: works with today's sites, much faster searches, no hanging
- Dead sites are grayed out with the reason (hover); no more error popups
- Fixed: TheMovieDB (20 best posters), TheTVDB, Blu-ray.com, PTGate, Filmiveeb, AlloCine
- Rewritten: Filmweb, movieplayer.it, PORT.hu, Filmposter-Archiv
- New sources (no key): IMDb (Cinemeta), TheMovieDB TV, TVmaze, Rotten Tomatoes, Letterboxd,
  Wikipedia, AniList, Kitsu
- New sources with your own free key (Home > API keys, with step-by-step help):
  fanart.tv, OMDb, MDBList, Trakt, Simkl
- IMDb rating works again (imdb.com blocks apps now); 8-digit IMDb ids supported
- Options > IMDb > "Rating shown on movie sheets": Original / Rotten Tomatoes / Both,
  plus new sheet fields %IMDBRATING% %RT_TOMATOMETER% %RT_AUDIENCE% %LETTERBOXDRATING% %TRAKTRATING%
- Home > Customize > "Sheet text": fix overlapping or too long sheet text per template
  (font size, position, box size, live preview); long text is shrunk to fit automatically
- WebP images supported (converted to JPEG when used)
- "Generate" saves images in under a second (was up to a minute per image)
- https images now show in the backdrop and cover lists; real image sizes shown

Source: https://github.com/Heyman1Niceshot/ThumbGen
