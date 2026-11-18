# Song importer

## Supabase setup

1. In Table Editor, verify that `public."Song"` has the supplied schema, including an identity `songID` primary key, text asset columns, and nullable `song_ini`. The importer does not create or alter tables. Preserve the exact capitalization.
2. In Storage, create a bucket named `songs`. Leave **Public bucket disabled**. Set its file size limit above the largest local `song.ogg`. If restricting MIME types, allow `audio/ogg` and `text/plain`.
3. In SQL Editor, run the following once to permit downloads by signed-in accounts:

```sql
create policy "Signed-in song downloads"
on storage.objects for select
to authenticated
using (bucket_id = 'songs');
```

Use your chosen bucket name in this policy if different. Review existing Storage policies: permissive policies combine, so existing broad policies may grant more access. Do not grant ordinary clients INSERT, UPDATE or DELETE for this bucket. Authentication does not impose per-account download rate or bandwidth limits.

4. In the project Connect/API settings, copy the project URL and a secret API key (or legacy `service_role` key). These privileged credentials allow the importer to write rows and files without client upload policies. Keep them local; never commit them or embed them in Unity or browser code.

## Run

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

## Retrieve and verify

A signed-in Supabase client can call `client.storage.from_('songs').download(row['song_ogg'])` (and likewise for `notes_chart`). Use the user's authenticated session, never the importer's privileged key. The bucket remains private; public URLs do not grant access. See [Supabase downloads](https://supabase.com/docs/reference/python/storage-from-download).

After import, verify three rows, NULL `song_ini`, and lengths 366316, 179643 and 164106 for Baile Inolvidable, Mimi's Delivery Service and Faint respectively. Rerun and verify the row count stays unchanged. Confirm downloads succeed with a signed-in client and fail with an anonymous client. These live checks require your Supabase project; local tests do not connect to it.
