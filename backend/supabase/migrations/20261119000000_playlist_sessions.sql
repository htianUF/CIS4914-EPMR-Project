ALTER TABLE public."Session" RENAME COLUMN "totalNotes" TO "totalNotesSpawned";
ALTER TABLE public."Session"
 ADD COLUMN perfect_sp double precision CHECK (perfect_sp BETWEEN 0 AND 1),
 ADD COLUMN "maxStrength" numeric,
 ADD COLUMN "totalNotesHit" integer,
 ADD COLUMN "totalNotesPressed" integer,
 ADD COLUMN "offnoteHits" integer,
 ADD COLUMN client_session_id uuid,
 ADD COLUMN difficulty_applied boolean NOT NULL DEFAULT false,
 ADD CONSTRAINT session_client_unique UNIQUE ("userID", client_session_id);
ALTER TABLE public."ShortPress" ADD COLUMN "songID" integer REFERENCES public."Song"("songID");
ALTER TABLE public."LongPress" ADD COLUMN "songID" integer REFERENCES public."Song"("songID");
ALTER TABLE public."LongPress" DROP COLUMN "allForcePoints";

-- TEMPORARY FIXTURE: TODO replace initial levels with an intake form.
CREATE OR REPLACE FUNCTION public.handle_new_user()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path TO ''
AS $function$
BEGIN
  INSERT INTO public."User" (
    "authUserID",
    "name",
    "email", speed_level, strength_level
  )
  VALUES (
    NEW.id,
    COALESCE(
      NULLIF(TRIM(NEW.raw_user_meta_data ->> 'name'), ''),
      SPLIT_PART(NEW.email, '@', 1)
    ),
    NEW.email, 0, 5
  );
  RETURN NEW;
END;
$function$;

CREATE OR REPLACE FUNCTION public.apply_dynamic_difficulty(sid integer, uid integer)
RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path = '' AS $$
DECLARE
  session_row public."Session";
  perfect_count numeric;
  short_count numeric;
  hit_count bigint;
  perfect_ratio numeric;
  measured_strength numeric;
  adjustment integer;
BEGIN
  -- Match upload's lock order. Concurrent sessions and retries serialize per user.
  PERFORM 1 FROM public."User" WHERE "userID" = uid FOR UPDATE;
  IF NOT FOUND THEN
    RAISE EXCEPTION 'User profile not found' USING ERRCODE = 'P0002';
  END IF;
  SELECT * INTO STRICT session_row FROM public."Session"
    WHERE "sessionID" = sid AND "userID" = uid FOR UPDATE;
  IF session_row.difficulty_applied THEN RETURN; END IF;

  SELECT COUNT(*) FILTER (WHERE accuracy <= 0.2), COUNT(*)
    INTO perfect_count, short_count
    FROM public."ShortPress" WHERE "sessionID" = sid AND "userID" = uid;
  hit_count := short_count + (SELECT COUNT(*) FROM public."LongPress"
    WHERE "sessionID" = sid AND "userID" = uid);
  perfect_ratio := CASE WHEN short_count = 0 THEN 0 ELSE perfect_count / short_count END;
  SELECT AVG(peak) INTO measured_strength FROM (
    SELECT MAX("maxForce") AS peak FROM public."LongPress"
      WHERE "sessionID" = sid AND "userID" = uid GROUP BY lane
  ) AS measured_lanes;

  -- Historical sessions have unknown counters: never score them as zero.
  IF session_row."totalNotesSpawned" IS NULL OR session_row."totalNotesPressed" IS NULL
    OR session_row."offnoteHits" IS NULL
    OR session_row."totalNotesSpawned" < hit_count
    OR session_row."totalNotesPressed" < hit_count
    OR session_row."offnoteHits" < 0
    OR session_row."offnoteHits" > session_row."totalNotesPressed" - hit_count THEN
    RAISE EXCEPTION 'Invalid or incomplete session counts' USING ERRCODE = '22023';
  END IF;

  -- Inputs: perfect_ratio = perfect recorded short hits / all recorded short hits;
  -- missed = spawned minus recorded hits; offnoteHits = unmatched input edges;
  -- totalNotesSpawned normalizes both penalties.
  -- Binary +/-1 is a design choice for simplicity under time constraints.
  IF session_row."totalNotesSpawned" > 0 THEN
    -- Cross-multiply Q >= 0.67 using exact numeric arithmetic. This avoids
    -- rounding a score at the threshold into the decreasing branch.
    adjustment := CASE WHEN short_count > 0 AND
      perfect_count * session_row."totalNotesSpawned"
      - short_count * (session_row."totalNotesSpawned" - hit_count + session_row."offnoteHits")
      >= 0.67 * short_count * session_row."totalNotesSpawned"
      THEN 1 ELSE -1 END;
    UPDATE public."User" SET
      speed_level = LEAST(9, GREATEST(0, COALESCE(speed_level, 0) + adjustment)),
      strength_level = CASE WHEN measured_strength IS NULL THEN strength_level
        ELSE ROUND(measured_strength + 1.5)::integer END
      WHERE "userID" = uid;
  END IF;
  UPDATE public."Session" SET perfect_sp = perfect_ratio,
    "maxStrength" = measured_strength, "totalNotesHit" = hit_count, difficulty_applied = true
    WHERE "sessionID" = sid AND "userID" = uid;
END $$;
REVOKE ALL ON FUNCTION public.apply_dynamic_difficulty(integer,integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.apply_dynamic_difficulty(integer,integer) TO service_role;
