## Supabase setup

If deploying to a Supabase production instance, use the following commands:
```bash
supabase login
supabase link --project-ref YOUR_PROJECT_ID
supabase db push --remote
supabase functions deploy
```

In Storage, create a bucket named `songs`. Leave **Public bucket disabled**. Set its file size limit above the largest local `song.ogg`. If restricting MIME types, allow `audio/ogg` and `text/plain`. Then, in SQL Editor, run the following once to permit downloads by signed-in accounts:

```sql
create policy "Signed-in song downloads"
on storage.objects for select
to authenticated
using (bucket_id = 'songs');
```

Use your chosen bucket name in this policy if different. Review existing Storage policies: permissive policies combine, so existing broad policies may grant more access. Do not grant ordinary clients INSERT, UPDATE or DELETE for this bucket. Authentication does not impose per-account download rate or bandwidth limits.

## Converting songs from .opus to .ogg format

https://www.enchor.us/ provides songs in a .opus format, which Unity does not support for playback. We need to preprocess songs to convert them into a .ogg format before we insert them into our database. The command to do that is:
```
ffmpeg -i song.opus -c:a vorbis -strict experimental -q:a 5 song.ogg
```
Some songs may use a guitar.opus file. In this case, alter the command.

## Import songs to Supabase

From the repository root:

```sh
python3 -m venv /tmp/epmr-import-env
/tmp/epmr-import-env/bin/pip install -r backend/requirements.txt
/tmp/epmr-import-env/bin/python backend/upload_song_to_supabase.py
```

Enter the project URL, privileged key, and bucket when prompted. As requested, prompts use `input()`, so the key is visible while entering it. Credentials are not saved.

The script reads all song directories in `Setlists/Setlist1`, independently of the working directory. `song.ini` supplies metadata; `song_length` is stored as milliseconds in `length`. Optional blank fields become NULL, and `song_ini` is always NULL. Only `notes.chart` and `song.ogg` are uploaded. Asset columns contain bucket-relative paths, not URLs or file contents.

Repeated runs update rows matched by chart path and overwrite their files. Renaming a source directory creates a new identity. Use the same bucket across runs. Run only one importer at a time: the supplied schema has no unique constraint on chart paths. Duplicate matches fail rather than choosing a row arbitrarily.

All local inputs are validated before remote writes. Individual remote failures are reported and the script exits nonzero. Storage uploads and database writes are not transactional; failures can leave files uploaded or partially refreshed. Rerun to repair incomplete imports.

Songs that are missing the required song.ogg or notes.chart file will fail as this is a requirement.
