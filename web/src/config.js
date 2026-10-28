// These are public browser credentials, not a Supabase secret/service-role key.
export const config = {
  url: import.meta.env.VITE_SUPABASE_URL || 'https://euuovtonzvkqdvdsfuww.supabase.co',
  publishableKey: import.meta.env.VITE_SUPABASE_PUBLISHABLE_KEY || 'sb_publishable_aIQiEhx2iwXL_uzW5yOB3Q_3tGU9TAB',
};
