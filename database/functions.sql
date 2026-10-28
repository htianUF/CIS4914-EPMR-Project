-- WARNING: This schema is for context only and is not meant to be run.
--some functions for handling a new user

-- adds a row to user upon new user authentication
CREATE OR REPLACE FUNCTION public.handle_new_user()
RETURNS trigger
LANGUAGE plpgsql
SECURITY definer
SET search_path = ''
AS $$
BEGIN
  INSERT INTO public."User" (
    "authUserID",
    "name",
    "email"
  )
  VALUES (
    NEW.id,
    NEW.raw_user_meta_data ->> 'name',
    NEW.email
  );
  RETURN NEW;
END;
$$;

CREATE TRIGGER on_auth_user_created
AFTER INSERT ON auth.users
FOR EACH ROW
EXECUTE FUNCTION public.handle_new_user();

-- adds results from new user assessment
CREATE OR REPLACE FUNCTION public.save_initial_assessment(
    p_speed_level integer,
    p_strength_level integer
)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = ''
AS $function$
BEGIN
    UPDATE public."User"
    SET
        "speedLevel" = p_speed_level,
        "strengthLevel" = p_strength_level
    WHERE "authUserID" = (SELECT auth.uid())
      AND "speedLevel" IS NULL
      AND "strengthLevel" IS NULL;

    IF NOT FOUND THEN
        RAISE EXCEPTION
            'Profile not found or initial assessment already submitted';
    END IF;
END;
$function$;

REVOKE ALL ON FUNCTION public.save_initial_assessment(integer, integer)
FROM PUBLIC, anon;

GRANT EXECUTE ON FUNCTION public.save_initial_assessment(integer, integer)
TO authenticated;