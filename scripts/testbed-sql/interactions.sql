-- The end of a statement that has u, matched and marks; a NULL star or like in marks leaves what is stored.
, written AS (
  INSERT INTO "Interactions" ("Id", "UserId", "AssetId", "IsStarred", "IsLiked", "HiddenAt", "ViewCount")
  SELECT gen_random_uuid(), m."UserId", m."AssetId", coalesce(m."IsStarred", i."IsStarred", FALSE),
    coalesce(m."IsLiked", i."IsLiked", FALSE), m."HiddenAt", 0
  FROM marks m
  LEFT JOIN "Interactions" i ON i."UserId" = m."UserId" AND i."AssetId" = m."AssetId"
  ON CONFLICT ("UserId", "AssetId") DO UPDATE
    SET "IsStarred" = excluded."IsStarred", "IsLiked" = excluded."IsLiked", "HiddenAt" = excluded."HiddenAt"
  RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM matched), (SELECT count(*) FROM written);
