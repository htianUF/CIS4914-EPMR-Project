# CIS4914-EPMR-Project
EPMR Project for UF CISE Senior Project (CIS4914).

## Dependencies

This project uses [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity#how-do-i-install-nugetforunity) to install the [Supabase C# SDK](https://github.com/supabase/supabase-csharp) dependency in Unity.


## Converting songs from .opus to .ogg format

https://www.enchor.us/ provides songs in a .opus format, which Unity does not support for playback. We need to preprocess songs to convert them into a .ogg format before we insert them into our database. The command to do that is:
```
ffmpeg -i song.opus -c:a vorbis -strict experimental -q:a 5 song.ogg
```

## Web user portal

The standalone Supabase login and profile portal is in [`web/`](web/README.md).
It displays the signed-in user's name, speed level, and strength level.
See its README for local startup, the required database access policies, and tests.

From the Project Branch, run the following:
```
cd web
npm ci
npm run dev
```
