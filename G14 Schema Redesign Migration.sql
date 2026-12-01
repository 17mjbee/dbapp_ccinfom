-- GROUP 14: LRT STATION MAINTENANCE -- SCHEMA REDESIGN (MIGRATION)
-- Matches the group's updated model: ONE additional table, `lines`.
-- Run ONCE, AFTER "GROUP14 Project Initial DB Creation Script-1.sql".
-- MySQL 8.0 / InnoDB. DDL statements auto-commit, so do not run this twice.
-- If it fails partway: DROP DATABASE g14_lrtmaint; re-run the initial script; then this one.
--
-- NOTE: LINES is a reserved word in MySQL, so the table name must always be
-- written with backticks: `lines`. Any query in the app must do the same,
-- e.g.  JOIN `lines` l ON l.linecode = s.linecode
--
-- What this fixes: line names are stored once in `lines`; stations only keep
-- linecode as a foreign key, so renaming a line cannot create conflicting names.
-- Everything else in the original six tables is unchanged.

USE g14_lrtmaint;

CREATE TABLE `lines` (
 linecode VARCHAR(15) NOT NULL,
 linename VARCHAR(50) NOT NULL,
 PRIMARY KEY (linecode)
) ENGINE = InnoDB;

-- Fails with a duplicate-key error if any line code had conflicting names,
-- which surfaces the inconsistency instead of hiding it.
INSERT INTO `lines` (linecode, linename)
SELECT DISTINCT linecode, linename FROM stations;

ALTER TABLE stations
 ADD CONSTRAINT fk_line_station FOREIGN KEY (linecode)
  REFERENCES `lines`(linecode) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE stations DROP COLUMN linename;

-- CHECK (expected: 2 lines, 10 stations, 0 stations without a line)
SELECT
 (SELECT COUNT(*) FROM `lines`) AS lines_count,
 (SELECT COUNT(*) FROM stations) AS stations_count,
 (SELECT COUNT(*) FROM stations s LEFT JOIN `lines` l ON l.linecode = s.linecode
   WHERE l.linecode IS NULL) AS stations_without_line;
