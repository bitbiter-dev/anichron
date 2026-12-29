WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
shown AS (
  UPDATE "Interactions" i SET "HiddenAt" = NULL
  FROM u WHERE i."UserId" = u."Id" AND i."HiddenAt" IS NOT NULL
  RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM shown);
