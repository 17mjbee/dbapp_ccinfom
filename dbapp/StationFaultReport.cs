using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;

namespace dbapp
{
    /// <summary>
    /// REPORT 1: Fault Reports by Station.
    /// One row per station, including stations with zero matching reports (LEFT JOIN).
    /// Called from Program.cs (Reports menu): StationFaultReport.Run(connectionString);
    /// </summary>
    public static class StationFaultReport
    {
        private const string MemberOwner = "Member 1";

        public static void Run(string connectionString)
        {
            using var con = new MySqlConnection(connectionString);
            con.Open();
            try
            {
                Run(con);
            }
            catch (InputClosedException)
            {
            }
            catch (MySqlException e)
            {
                Console.WriteLine("Database error: " + e.Message);
            }
        }

        public static void Run(MySqlConnection con)
        {
            Console.WriteLine("\n--- Report 1: Fault Reports by Station ---");

            DateTime start, end;
            while (true)
            {
                start = InputHelper.Date("First report date (yyyy-MM-dd): ", false)!.Value;
                end = InputHelper.Date("Last report date (yyyy-MM-dd): ", false)!.Value;
                if (start <= end) break;
                Console.WriteLine("  First date cannot be after the last date.");
            }

            string? lineCode = PickLine(con);
            string? station = PickStation(con, lineCode);
            string? category = InputHelper.EnumChoice("Equipment category:", FaultModule.Categories, true);
            string? priority = InputHelper.EnumChoice("Report priority:", FaultModule.Priorities, true);
            string? state = InputHelper.EnumChoice("Current fault state:", FaultModule.FaultStates, true);
            int minimum = InputHelper.NonNegativeInt("Minimum report count (Enter = 0): ", 0);

            using var cmd = new MySqlCommand { Connection = con };
            string sql = "SELECT s.stn_code, s.stn_name, l.linecode, "
                    + "COUNT(DISTINCT a.asset_no) AS asset_cnt, "
                    + "COUNT(f.fault_no) AS report_cnt, "
                    + "COALESCE(SUM(CASE WHEN f.faultst IN ('Open','Assigned') THEN 1 ELSE 0 END), 0) AS unresolved_cnt, "
                    + "MIN(f.reportdt) AS first_dt, MAX(f.reportdt) AS last_dt "
                    + "FROM stations s "
                    + "JOIN `lines` l ON l.linecode = s.linecode "
                    + "LEFT JOIN assets a ON a.stn_code = s.stn_code AND a.regdate <= @end";
            cmd.Parameters.AddWithValue("@end", end.Date);
            if (category != null)
            {
                sql += " AND a.assetype = @cat";
                cmd.Parameters.AddWithValue("@cat", category);
            }

            sql += " LEFT JOIN faults f ON f.asset_no = a.asset_no AND f.reportdt >= @start AND f.reportdt < @endNext";
            cmd.Parameters.AddWithValue("@start", start.Date);
            cmd.Parameters.AddWithValue("@endNext", end.Date.AddDays(1));
            if (priority != null)
            {
                sql += " AND f.priority = @prio";
                cmd.Parameters.AddWithValue("@prio", priority);
            }
            if (state != null)
            {
                sql += " AND f.faultst = @st";
                cmd.Parameters.AddWithValue("@st", state);
            }

            sql += " WHERE 1=1";
            if (lineCode != null)
            {
                sql += " AND l.linecode = @line";
                cmd.Parameters.AddWithValue("@line", lineCode);
            }
            if (station != null)
            {
                sql += " AND s.stn_code = @stn";
                cmd.Parameters.AddWithValue("@stn", station);
            }

            sql += " GROUP BY s.stn_code, s.stn_name, l.linecode "
                 + "HAVING COUNT(f.fault_no) >= @min "
                 + "ORDER BY report_cnt DESC, s.stn_code";
            cmd.Parameters.AddWithValue("@min", minimum);
            cmd.CommandText = sql;

            string divider = new string('=', 120);
            Console.WriteLine("\n" + divider);
            Console.WriteLine("REPORT 1: FAULT REPORTS BY STATION   (" + MemberOwner + ")");
            Console.WriteLine($"Period: {start:yyyy-MM-dd} to {end:yyyy-MM-dd} (inclusive) | Date basis: faults.reportdt");
            Console.WriteLine($"Filters: line={OrAll(lineCode)}, station={OrAll(station)}, category={OrAll(category)}, "
                    + $"priority={OrAll(priority)}, state={OrAll(state)}, min reports={minimum}");
            Console.WriteLine(divider);
            Console.WriteLine($"{"Stn",-7} {"Station Name",-24} {"Line",-8} {"Assets",6} {"Reports",8} {"Unresolved",10}  {"Earliest",-16} {"Latest",-16}");

            int rows = 0;
            long totalReports = 0;
            long totalUnresolved = 0;

            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    long assets = r.GetInt64(3);
                    long reports = r.GetInt64(4);
                    long unresolved = Convert.ToInt64(r.GetValue(5));
                    string first = r.IsDBNull(6) ? "" : InputHelper.Show(r.GetDateTime(6));
                    string last = r.IsDBNull(7) ? "" : InputHelper.Show(r.GetDateTime(7));

                    Console.WriteLine($"{r.GetString(0),-7} {InputHelper.Cut(r.GetString(1), 24),-24} {r.GetString(2),-8} "
                            + $"{assets,6} {reports,8} {unresolved,10}  {first,-16} {last,-16}");
                    rows++;
                    totalReports += reports;
                    totalUnresolved += unresolved;
                }
            }

            Console.WriteLine(divider);
            if (rows == 0)
            {
                Console.WriteLine(minimum > 0
                        ? "No station has at least " + minimum + " matching report(s)."
                        : "No station matches the selected line/station filters.");
            }
            else
            {
                Console.WriteLine($"{rows} station(s), {totalReports} report(s), {totalUnresolved} unresolved (Open/Assigned).");
            }
        }

        private static string? PickLine(MySqlConnection con)
        {
            var codes = new List<string>();
            var labels = new List<string>();
            using (var cmd = new MySqlCommand("SELECT linecode, linename FROM `lines` ORDER BY linecode", con))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    codes.Add(r.GetString(0));
                    labels.Add(r.GetString(0) + " " + r.GetString(1));
                }
            }
            int n = InputHelper.Menu("Line:", labels, "Any");
            return n == 0 ? null : codes[n - 1];
        }

        private static string? PickStation(MySqlConnection con, string? lineCode)
        {
            var codes = new List<string>();
            var labels = new List<string>();
            string sql = "SELECT stn_code, stn_name FROM stations"
                    + (lineCode != null ? " WHERE linecode = @line" : "")
                    + " ORDER BY stn_code";
            using (var cmd = new MySqlCommand(sql, con))
            {
                if (lineCode != null) cmd.Parameters.AddWithValue("@line", lineCode);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    codes.Add(r.GetString(0));
                    labels.Add(r.GetString(0) + " " + r.GetString(1));
                }
            }
            int n = InputHelper.Menu("Station:", labels, "Any");
            return n == 0 ? null : codes[n - 1];
        }

        private static string OrAll(string? s) => s ?? "All";
    }
}