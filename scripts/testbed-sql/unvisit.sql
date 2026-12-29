WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
forgotten AS (DELETE FROM "LibraryVisits" v USING u WHERE v."UserId" = u."Id" RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM forgotten);
