WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT (SELECT count(*) FROM u), (
  SELECT coalesce(jsonb_agg(jsonb_build_object(
      'id', a."Id", 'path', a."FilePath", 'hash', a."ContentHash", 'deleted', a."IsSoftDeleted",
      'liked', coalesce(i."IsLiked", FALSE), 'starred', coalesce(i."IsStarred", FALSE), 'hidden', i."HiddenAt" IS NOT NULL)
    ORDER BY a."FilePath"), '[]'::jsonb)
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  LEFT JOIN "Interactions" i ON i."AssetId" = a."Id" AND i."UserId" = u."Id");
