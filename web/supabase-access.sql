-- Run once in the project's Supabase SQL Editor after reviewing existing policies.
-- Uses the EXISTING public."User" table; does not create or copy profile data.
-- Assumes its email matches the verified Supabase Auth account email exactly.
begin;

alter table public."User" enable row level security;

-- Browser users can read only the fields used by this portal and its email filter.
revoke select on table public."User" from anon, authenticated;
grant select (name, speed_level, strength_level, email)
  on public."User" to authenticated;

-- RESTRICTIVE guards still apply if another existing policy allows broad reads.
-- Unique names intentionally fail on rerun rather than silently replacing policies.
create policy "epmr_portal_no_anonymous_reads"
  on public."User" as restrictive for select to anon using (false);

create policy "epmr_portal_own_email_guard"
  on public."User" as restrictive for select to authenticated
  using (email = (select auth.jwt() ->> 'email'));

create policy "epmr_portal_read_own_profile"
  on public."User" for select to authenticated
  using (email = (select auth.jwt() ->> 'email'));

commit;
