WITH cleared AS (DELETE FROM "SignInFailures" RETURNING 1) SELECT count(*) FROM cleared;
