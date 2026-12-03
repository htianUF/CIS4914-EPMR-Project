// These are public browser credentials, not a Supabase secret/service-role key.
export const config = {
  url: import.meta.env.VITE_SUPABASE_URL || 'http://127.0.0.1:54321',
  publishableKey: import.meta.env.VITE_SUPABASE_PUBLISHABLE_KEY || 'sb_publishable_ACJWlzQHlZjBrEguHvfOxg_3BJgxAaH',
};
