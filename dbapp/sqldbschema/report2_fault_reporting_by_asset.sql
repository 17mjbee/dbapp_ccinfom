-- REPORT 2: FAULT REPORTING BY ASSET  |  Member 2 (Al Awwad, Ghazie)
-- Database: G14_lrtmaint (MySQL 8.0)
-- One row per asset registered on or before the end date, including assets with zero
-- matching reports. Date basis: faults.reportdt (inclusive start date and end date).
-- Set a filter to NULL to remove that restriction. @min_count = 0 keeps zero-activity assets.

USE G14_lrtmaint;

SET @start_date = '2026-01-01';   -- first report date (inclusive)
SET @end_date   = '2026-10-31';   -- last report date (inclusive); must not be before @start_date
SET @asset_no   = NULL;           -- e.g. 'AS-01-008'
SET @stn_code   = NULL;           -- e.g. 'ST-01'
SET @category   = NULL;           -- 'Elevator','Escalator','Pump','Lighting','HVAC'
SET @priority   = NULL;           -- 'Low','Normal','High','Urgent'
SET @fault_st   = NULL;           -- 'Open','Assigned','Resolved','Cancelled'
SET @min_count  = 0;              -- nonnegative whole number

-- Exclusive next-day boundary so the stored DATETIME is compared without casting it.
SET @end_next = DATE_ADD(@end_date, INTERVAL 1 DAY);

SELECT a.asset_no            AS `Asset`,
       s.stn_code            AS `Station Code`,
       s.stn_name            AS `Station Name`,
       a.assetype            AS `Category`,
       a.assetst             AS `Current Condition`,
       COUNT(f.fault_no)     AS `Report Count`,
       MIN(f.reportdt)       AS `Earliest Report`,
       MAX(f.reportdt)       AS `Latest Report`
FROM assets a
JOIN stations s
  ON s.stn_code = a.stn_code
LEFT JOIN faults f                       -- report filters live in ON, so zero-activity assets stay
  ON  f.asset_no  = a.asset_no
  AND f.reportdt >= @start_date
  AND f.reportdt <  @end_next
  AND (@priority IS NULL OR f.priority = @priority)
  AND (@fault_st IS NULL OR f.faultst  = @fault_st)
WHERE a.regdate <= @end_date             -- registered by the selected end date
  AND (@asset_no IS NULL OR a.asset_no = @asset_no)
  AND (@stn_code IS NULL OR a.stn_code = @stn_code)
  AND (@category IS NULL OR a.assetype = @category)
GROUP BY a.asset_no, s.stn_code, s.stn_name, a.assetype, a.assetst
HAVING COUNT(f.fault_no) >= @min_count
ORDER BY `Report Count` DESC, a.asset_no;
