import { createClient } from '@supabase/supabase-js';
import { config } from './config.js';

export const client = createClient(config.url, config.publishableKey);
