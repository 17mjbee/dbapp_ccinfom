using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace dbapp
{
    class Program
    {
        private static readonly string[] MainMenuOptions =
        {
            "Station Management & Asset Registration",
            "Fault Reporting & Resolution Review",
            "Work Orders & Technician Effort Logs",
            "Verification Management",
            "Reports",
            "Exit"
        };

        private static readonly string[] ReportOptions =
        {
            "Fault Reports by Station",
            "Fault Reporting by Asset",
            "Recorded Technician Effort by Station and Work Kind",
            "Verification Visits by Station & Verdict",
            "Back"
        };

        static void Main(string[] args)
        {
            string connectionString = "Server=localhost;Port=3306;Database=g14_lrtmaint;Uid=root;Pwd=p@ssword;";
            using (var connection = new MySqlConnection(connectionString))
            {
                connection.Open();

                using var cmd = new MySqlCommand("SELECT VERSION();", connection);
                Console.WriteLine($"MySQL version: {cmd.ExecuteScalar()}");
            }

            ShowMainMenu(connectionString);
        }

        private static void ShowMainMenu(string connectionString)
        {
            bool running = true;

            while (running)
            {
                int selection = ShowMenu("MRT-3 Fault Reporting Database", MainMenuOptions);

                switch (selection)
                {
                    case 0:
                    case 1:
                    case 2:
                    case 3:
                        ShowPlaceholder(MainMenuOptions[selection]);
                        break;
                    case 4:
                        ShowReportsMenu(connectionString);
                        break;
                    case 5:
                    case -1:
                        running = false;
                        break;
                }
            }

            Console.WriteLine("Goodbye.");
        }

        private static void ShowReportsMenu(string connectionString)
        {
            bool showingReports = true;

            while (showingReports)
            {
                int selection = ShowMenu("Reports", ReportOptions);

                if (selection == -1 || selection == ReportOptions.Length - 1)
                {
                    showingReports = false;
                }
                else if (selection >= 0)
                {
                    if (selection == 2)
                    {
                        RunTechnicianEffortReport(connectionString);
                    }
                    else if (selection == 3)
                    {
                        RunVerificationVisitsReport(connectionString);
                    }
                    else
                    {
                        ShowPlaceholder($"{ReportOptions[selection]} report");
                    }
                }
            }
        }

        private static void RunTechnicianEffortReport(string connectionString)
        {
            using var connection = new MySqlConnection(connectionString);
            connection.Open();

            Console.WriteLine();
            Console.WriteLine("Recorded Technician Effort by Station and Work Kind");

            DateTime? startDate = ReadDate("Start work date (yyyy-MM-dd): ");
            if (startDate is null)
            {
                return;
            }

            DateTime? endDate;
            do
            {
                endDate = ReadDate("End work date (yyyy-MM-dd): ");
                if (endDate is null)
                {
                    return;
                }

                if (endDate.Value < startDate.Value)
                {
                    Console.WriteLine("End date must be on or after the start date.");
                }
            }
            while (endDate.Value < startDate.Value);

            List<(string Label, string Value)> stations = LoadStationChoices(connection);
            List<(string Label, string Value)> technicians = LoadTechnicianChoices(connection);

            string? stationCode = ReadOptionalChoice("Station", stations, out bool cancelled);
            if (cancelled)
            {
                return;
            }

            string? orderKind = ReadOptionalChoice(
                "Order kind",
                new List<(string Label, string Value)>
                {
                    ("Corrective", "Corrective"),
                    ("Preventive", "Preventive")
                },
                out cancelled);
            if (cancelled)
            {
                return;
            }

            string? equipmentCategory = ReadOptionalChoice(
                "Equipment category",
                new List<(string Label, string Value)>
                {
                    ("Elevator", "Elevator"),
                    ("Escalator", "Escalator"),
                    ("Pump", "Pump"),
                    ("Lighting", "Lighting"),
                    ("HVAC", "HVAC")
                },
                out cancelled);
            if (cancelled)
            {
                return;
            }

            Console.WriteLine("Technician names are matched as text, not as unique staff identities.");
            string? technicianName = ReadOptionalChoice("Recorded technician name", technicians, out cancelled);
            if (cancelled)
            {
                return;
            }

            decimal? minimumHours = ReadMinimumHours(out cancelled);
            if (cancelled)
            {
                return;
            }

            DisplayTechnicianEffortReport(
                connection,
                startDate.Value,
                endDate.Value,
                stationCode,
                orderKind,
                equipmentCategory,
                technicianName,
                minimumHours);
        }

        private static List<(string Label, string Value)> LoadStationChoices(MySqlConnection connection)
        {
            var choices = new List<(string Label, string Value)>();
            using var command = new MySqlCommand(
                "SELECT stn_code, stn_name FROM stations ORDER BY stn_code;",
                connection);
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                string code = reader.GetString(0);
                string name = reader.GetString(1);
                choices.Add(($"{code} - {name}", code));
            }

            return choices;
        }

        private static List<(string Label, string Value)> LoadTechnicianChoices(MySqlConnection connection)
        {
            var choices = new List<(string Label, string Value)>();
            using var command = new MySqlCommand(
                "SELECT DISTINCT techname FROM worklogs ORDER BY techname;",
                connection);
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                string technicianName = reader.GetString(0);
                choices.Add((technicianName, technicianName));
            }

            return choices;
        }

        private static string? ReadOptionalChoice(
            string title,
            IReadOnlyList<(string Label, string Value)> options,
            out bool cancelled)
        {
            cancelled = false;
            Console.WriteLine();
            Console.WriteLine($"{title} filter (optional):");
            Console.WriteLine("0. No filter");

            for (int i = 0; i < options.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {options[i].Label}");
            }

            while (true)
            {
                Console.Write($"Select 0-{options.Count}: ");
                string? input = Console.ReadLine();

                if (input is null)
                {
                    cancelled = true;
                    return null;
                }

                if (string.IsNullOrWhiteSpace(input))
                {
                    return null;
                }

                if (int.TryParse(input, out int selection) &&
                    selection >= 0 &&
                    selection <= options.Count)
                {
                    return selection == 0 ? null : options[selection - 1].Value;
                }

                Console.WriteLine($"Enter a number from 0 to {options.Count}.");
            }
        }

        private static DateTime? ReadDate(string prompt)
        {
            while (true)
            {
                Console.Write(prompt);
                string? input = Console.ReadLine();
                if (input is null)
                {
                    return null;
                }

                if (DateTime.TryParseExact(
                    input.Trim(),
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime date))
                {
                    return date;
                }

                Console.WriteLine("Enter a valid date in yyyy-MM-dd format.");
            }
        }

        private static decimal? ReadMinimumHours(out bool cancelled)
        {
            cancelled = false;

            while (true)
            {
                Console.Write("Minimum total technician hours (blank for no minimum): ");
                string? input = Console.ReadLine();
                if (input is null)
                {
                    cancelled = true;
                    return null;
                }

                if (string.IsNullOrWhiteSpace(input))
                {
                    return null;
                }

                if (decimal.TryParse(
                    input.Trim(),
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out decimal minimumHours) &&
                    minimumHours >= 0)
                {
                    return minimumHours;
                }

                Console.WriteLine("Enter a nonnegative number, or leave it blank.");
            }
        }

        private static void DisplayTechnicianEffortReport(
            MySqlConnection connection,
            DateTime startDate,
            DateTime endDate,
            string? stationCode,
            string? orderKind,
            string? equipmentCategory,
            string? technicianName,
            decimal? minimumHours)
        {
            var conditions = new List<string>
            {
                "wl.workdate >= @StartDate",
                "wl.workdate <= @EndDate"
            };
            using var command = new MySqlCommand { Connection = connection };

            command.Parameters.Add("@StartDate", MySqlDbType.Date).Value = startDate;
            command.Parameters.Add("@EndDate", MySqlDbType.Date).Value = endDate;
            AddOptionalFilter(command, conditions, stationCode, "s.stn_code = @StationCode", "@StationCode");
            AddOptionalFilter(command, conditions, orderKind, "wo.wotype = @OrderKind", "@OrderKind");
            AddOptionalFilter(command, conditions, equipmentCategory, "a.assetype = @EquipmentCategory", "@EquipmentCategory");
            AddOptionalFilter(command, conditions, technicianName, "wl.techname = @TechnicianName", "@TechnicianName");

            var query = new StringBuilder(
                "SELECT s.stn_code, s.stn_name, wo.wotype, " +
                "COUNT(*) AS effort_entry_count, " +
                "COUNT(DISTINCT wo.wo_no) AS distinct_order_count, " +
                "COUNT(DISTINCT a.asset_no) AS distinct_asset_count, " +
                "SUM(wl.laborhrs) AS total_technician_hours " +
                "FROM worklogs wl " +
                "JOIN workorders wo ON wo.wo_no = wl.wo_no " +
                "JOIN assets a ON a.asset_no = wo.asset_no " +
                "JOIN stations s ON s.stn_code = a.stn_code " +
                $"WHERE {string.Join(" AND ", conditions)} " +
                "GROUP BY s.stn_code, s.stn_name, wo.wotype ");

            if (minimumHours.HasValue)
            {
                query.Append("HAVING SUM(wl.laborhrs) >= @MinimumHours ");
                command.Parameters.Add("@MinimumHours", MySqlDbType.Decimal).Value = minimumHours.Value;
            }

            query.Append("ORDER BY total_technician_hours DESC, s.stn_code ASC, wo.wotype ASC;");
            command.CommandText = query.ToString();

            using var reader = command.ExecuteReader();
            Console.WriteLine();
            Console.WriteLine(
                "Station Code | Station Name | Kind | Effort Entry Count | Distinct Orders | Distinct Assets | Total Technician Hours");

            if (!reader.HasRows)
            {
                Console.WriteLine("No qualifying saved effort entries matched this period and these filters.");
                return;
            }

            while (reader.Read())
            {
                Console.WriteLine(
                    $"{reader.GetString(0)} | {reader.GetString(1)} | {reader.GetString(2)} | " +
                    $"{reader.GetInt64(3)} | {reader.GetInt64(4)} | {reader.GetInt64(5)} | " +
                    $"{reader.GetDecimal(6).ToString("0.00", CultureInfo.InvariantCulture)}");
            }
        }

        private static void RunVerificationVisitsReport(string connectionString)
        {
            using var connection = new MySqlConnection(connectionString);
            connection.Open();

            Console.WriteLine();
            Console.WriteLine("Verification Visits by Station and Verdict");

            DateTime? startDate = ReadDate("Start verification date (yyyy-MM-dd): ");
            if (startDate is null)
            {
                return;
            }

            DateTime? endDate;
            do
            {
                endDate = ReadDate("End verification date (yyyy-MM-dd): ");
                if (endDate is null)
                {
                    return;
                }

                if (endDate.Value < startDate.Value)
                {
                    Console.WriteLine("End date must be on or after the start date.");
                }
            }
            while (endDate.Value < startDate.Value);

            List<(string Label, string Value)> stations = LoadStationChoices(connection);

            string? stationCode = ReadOptionalChoice("Station", stations, out bool cancelled);
            if (cancelled)
            {
                return;
            }

            string? verdict = ReadOptionalChoice(
                "Verdict",
                new List<(string Label, string Value)>
                {
                    ("Accepted", "Accepted"),
                    ("FurtherWork", "FurtherWork"),
                    ("NotVerified", "NotVerified")
                },
                out cancelled);
            if (cancelled)
            {
                return;
            }

            string? workType = ReadOptionalChoice(
                "Work type",
                new List<(string Label, string Value)>
                {
                    ("Corrective", "Corrective"),
                    ("Preventive", "Preventive")
                },
                out cancelled);
            if (cancelled)
            {
                return;
            }

            string? equipmentCategory = ReadOptionalChoice(
                "Equipment category",
                new List<(string Label, string Value)>
                {
                    ("Elevator", "Elevator"),
                    ("Escalator", "Escalator"),
                    ("Pump", "Pump"),
                    ("Lighting", "Lighting"),
                    ("HVAC", "HVAC")
                },
                out cancelled);
            if (cancelled)
            {
                return;
            }

            int? minimumVisits = ReadMinimumVisitCount(out cancelled);
            if (cancelled)
            {
                return;
            }

            DisplayVerificationVisitsReport(
                connection,
                startDate.Value,
                endDate.Value,
                stationCode,
                verdict,
                workType,
                equipmentCategory,
                minimumVisits);
        }

        private static int? ReadMinimumVisitCount(out bool cancelled)
        {
            cancelled = false;

            while (true)
            {
                Console.Write("Minimum visit count (blank for no minimum): ");
                string? input = Console.ReadLine();
                if (input is null)
                {
                    cancelled = true;
                    return null;
                }

                if (string.IsNullOrWhiteSpace(input))
                {
                    return null;
                }

                if (int.TryParse(input.Trim(), out int minimum) && minimum >= 0)
                {
                    return minimum;
                }

                Console.WriteLine("Enter a nonnegative whole number, or leave it blank.");
            }
        }

        private static void DisplayVerificationVisitsReport(
            MySqlConnection connection,
            DateTime startDate,
            DateTime endDate,
            string? stationCode,
            string? verdict,
            string? workType,
            string? equipmentCategory,
            int? minimumVisits)
        {
            // verdate is DATETIME: inclusive start, exclusive next-day end, no cast on the column.
            var conditions = new List<string>
            {
                "v.verdate >= @StartDate",
                "v.verdate < @EndExclusive"
            };
            using var command = new MySqlCommand { Connection = connection };

            command.Parameters.Add("@StartDate", MySqlDbType.DateTime).Value = startDate.Date;
            command.Parameters.Add("@EndExclusive", MySqlDbType.DateTime).Value = endDate.Date.AddDays(1);
            AddOptionalFilter(command, conditions, stationCode, "s.stn_code = @StationCode", "@StationCode");
            AddOptionalFilter(command, conditions, verdict, "v.verdict = @Verdict", "@Verdict");
            AddOptionalFilter(command, conditions, workType, "wo.wotype = @WorkType", "@WorkType");
            AddOptionalFilter(command, conditions, equipmentCategory, "a.assetype = @EquipmentCategory", "@EquipmentCategory");

            var query = new StringBuilder(
                "SELECT s.stn_code, s.stn_name, v.verdict, " +
                "COUNT(*) AS visit_count, " +
                "COUNT(DISTINCT v.wo_no) AS distinct_orders, " +
                "MIN(v.verdate) AS earliest_visit, " +
                "MAX(v.verdate) AS latest_visit " +
                "FROM verifications v " +
                "JOIN workorders wo ON wo.wo_no = v.wo_no " +
                "JOIN assets a ON a.asset_no = wo.asset_no " +
                "JOIN stations s ON s.stn_code = a.stn_code " +
                $"WHERE {string.Join(" AND ", conditions)} " +
                "GROUP BY s.stn_code, s.stn_name, v.verdict ");

            if (minimumVisits.HasValue)
            {
                query.Append("HAVING COUNT(*) >= @MinimumVisits ");
                command.Parameters.Add("@MinimumVisits", MySqlDbType.Int32).Value = minimumVisits.Value;
            }

            query.Append("ORDER BY visit_count DESC, s.stn_code ASC, v.verdict ASC;");
            command.CommandText = query.ToString();

            Console.WriteLine();
            Console.WriteLine("Report 4: Verification Visits by Station and Verdict");
            Console.WriteLine("Owner: Member 4");
            Console.WriteLine($"Date range: {startDate:yyyy-MM-dd} to {endDate:yyyy-MM-dd} (inclusive)");
            Console.WriteLine("Date basis: verification visit timestamp");
            Console.WriteLine(
                $"Filters: Station = {stationCode ?? "All"}; Verdict = {verdict ?? "All"}; " +
                $"Work type = {workType ?? "All"}; Equipment category = {equipmentCategory ?? "All"}");
            Console.WriteLine(
                $"Minimum visit count: {(minimumVisits.HasValue ? minimumVisits.Value.ToString(CultureInfo.InvariantCulture) : "None")}");
            Console.WriteLine("Note: an order may appear under several verdicts; distinct-order counts are per group and are not summed.");
            Console.WriteLine();

            using var reader = command.ExecuteReader();
            Console.WriteLine(
                "Station Code | Station Name | Verdict | Visit Count | Distinct Orders | Earliest Visit | Latest Visit");

            if (!reader.HasRows)
            {
                Console.WriteLine(
                    "No verification visits were recorded in this period that match these filters and minimum (based on visit timestamp).");
                return;
            }

            while (reader.Read())
            {
                Console.WriteLine(
                    $"{reader.GetString(0)} | {reader.GetString(1)} | {reader.GetString(2)} | " +
                    $"{reader.GetInt64(3)} | {reader.GetInt64(4)} | " +
                    $"{reader.GetDateTime(5).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} | " +
                    $"{reader.GetDateTime(6).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
            }
        }
        private static void AddOptionalFilter(
            MySqlCommand command,
            List<string> conditions,
            string? value,
            string condition,
            string parameterName)
        {
            if (value is null)
            {
                return;
            }

            conditions.Add(condition);
            command.Parameters.Add(parameterName, MySqlDbType.VarChar).Value = value;
        }

        private static void ShowPlaceholder(string featureName)
        {
            Console.WriteLine();
            Console.WriteLine($"{featureName} is boilerplate and has not been implemented yet.");
            Console.WriteLine("Press Enter to return to the menu.");
            Console.ReadLine();
        }

        private static int ShowMenu(string title, string[] options)
        {
            Console.WriteLine();
            Console.WriteLine($"=== {title} ===");

            for (int i = 0; i < options.Length; i++)
            {
                Console.WriteLine($"{i + 1}. {options[i]}");
            }

            while (true)
            {
                Console.Write("Select an option: ");
                string? input = Console.ReadLine();

                if (input is null)
                {
                    return -1;
                }

                if (int.TryParse(input, out int selection) &&
                    selection >= 1 &&
                    selection <= options.Length)
                {
                    return selection - 1;
                }

                Console.WriteLine($"Enter a number from 1 to {options.Length}.");
            }
        }
    }
}
