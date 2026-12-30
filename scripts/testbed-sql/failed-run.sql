WITH failed AS (
  UPDATE "WorkItems" SET "Status" = 'Failed', "Error" = 'A made-up failure, for the hands-on checks'
  WHERE "Id" = (SELECT "Id" FROM "WorkItems" WHERE "Status" = 'Succeeded' ORDER BY "FinishedAt" DESC LIMIT 1)
  RETURNING 1)
SELECT count(*), count(*) FROM failed;
