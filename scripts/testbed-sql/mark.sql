WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
matched AS (
  SELECT u."Id" AS "UserId", a."Id" AS "AssetId", row_number() OVER (ORDER BY a."FilePath") AS n
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND NOT c."IsDisabled"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  WHERE NOT a."IsSoftDeleted" AND NOT a."IsLivePhotoVideo"),
marks AS (
  SELECT "UserId", "AssetId", n % 5 = 1 AS "IsStarred", n % 3 = 0 AS "IsLiked", CASE WHEN n % 7 = 2 THEN now() END AS "HiddenAt"
  FROM matched WHERE n % 3 = 0 OR n % 5 = 1 OR n % 7 = 2)
