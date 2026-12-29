WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
unseen AS (DELETE FROM "SeenDays" s USING u WHERE s."UserId" = u."Id" RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM unseen);
