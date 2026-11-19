-- Private song assets, limited to 15 MiB per file.
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('songs', 'songs', false, 15728640, array['audio/ogg', 'text/plain']);

create policy "Signed-in song downloads"
on storage.objects for select
to authenticated
using (bucket_id = 'songs');

GRANT UPDATE ON public."Song" TO service_role;