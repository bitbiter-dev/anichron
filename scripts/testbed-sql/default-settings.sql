WITH changed AS (
  UPDATE "Users" SET "Language" = NULL, "Glass_Blur" = NULL, "Glass_Opacity" = NULL,
    "StoryOpeningEnabled" = TRUE, "StoryReactionsEnabled" = TRUE, "StoryYearChangeEnabled" = TRUE
  WHERE "Username" = lower(trim(:'name'))
  RETURNING 1)
SELECT count(*), count(*) FROM changed;
