WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
matched AS (
  SELECT u."Id" AS "UserId", a."Id" AS "AssetId", a."FilePath"
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND NOT c."IsDisabled"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  WHERE NOT a."IsSoftDeleted" AND NOT a."IsLivePhotoVideo" AND a."BurstId" IS NULL
    AND a."FilePath" NOT LIKE 'features/%'
    AND NOT EXISTS (
      SELECT 1 FROM "Interactions" i WHERE i."AssetId" = a."Id" AND i."UserId" = u."Id" AND i."HiddenAt" IS NOT NULL)),
marks AS (
  SELECT "UserId", "AssetId", NULL::boolean AS "IsStarred", NULL::boolean AS "IsLiked", now() AS "HiddenAt"
  FROM matched WHERE (SELECT count(*) FROM matched) >= :'value'::int
  ORDER BY "FilePath" LIMIT :'value'::int)
