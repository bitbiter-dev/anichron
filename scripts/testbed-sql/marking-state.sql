WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT
  (SELECT c."Id" FROM u JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND c."RootPath" = :'value'),
  (SELECT count(*) FROM u JOIN "Interactions" i ON i."UserId" = u."Id");
