WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
matched AS (SELECT key AS "FilePath", value AS "State" FROM jsonb_each_text(:'value'::jsonb)),
marks AS (
  SELECT u."Id" AS "UserId", a."Id" AS "AssetId", m."State" = 'star' AS "IsStarred", NULL::boolean AS "IsLiked",
    CASE WHEN m."State" = 'hide' THEN now() END AS "HiddenAt"
  FROM matched m
  JOIN "MediaAssets" a ON a."FilePath" = m."FilePath" AND NOT a."IsSoftDeleted"
  JOIN "StorageConfigs" c ON c."Id" = a."StorageConfigId" AND NOT c."IsDisabled"
  JOIN u ON u."Id" = c."UserId")
