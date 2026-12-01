using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;

namespace dbapp
{
    /// <summary>
    /// REPORT 2: Fault Reporting by Asset.
    /// One row per asset registered by the end date, including assets with zero reports (LEFT JOIN).
    /// Called from Program.cs (Reports menu):  FaultReport.Run(connectionString);
    /// </summary>
    public static class FaultReport
    {
        private const string MemberOwner = "Member 2 - Al Awwad, Ghazie";

        /// <summary>Entry point for the Reports menu.</summary>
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

        /// <summary>Entry point from inside the Fault module (reuses its open connection).</summary>
        public static void Run(MySqlConnection con)
        {
            Console.WriteLine("\n--- Report 2: Fault Reporting by Asset ---");

            DateTime start, end;
            while (true)
            {
                start = InputHelper.Date("First report date (yyyy-MM-dd): ", false)!.Value;
                end = InputHelper.Date("Last report date (yyyy-MM-dd): ", false)!.Value;
                if (start <= end) break;
                Console.WriteLine("  First date cannot be after the last date.");
            }
            string? asset;
            while (true)
            {
                asset = InputHelper.Text("Asset tag (Enter = all): ", 20, false);
                if (asset == null || AssetExists(con, asset)) break;
                Console.WriteLine("  No asset '" + asset + "'.");
            }
            string? station = PickStation(con);
            string? category = InputHelper.EnumChoice("Equipment category:", FaultModule.Categories, true);
            string? priority = InputHelper.EnumChoice("Report priority:", FaultModule.Priorities, true);
            string? state = InputHelper.EnumChoice("Current fault state:", FaultModule.FaultStates, true);
            int minimum = InputHelper.NonNegativeInt("Minimum report count (Enter = 0): ", 0);

            // Fault filters go in the ON clause so assets with zero matches are kept.
            using var cmd = new MySqlCommand { Connection = con };
            string sql = "SELECT a.asset_no, s.stn_code, s.stn_name, a.assetype, a.assetst, "
                    + "COUNT(f.fault_no) AS n, MIN(f.reportdt) AS first_dt, MAX(f.reportdt) AS last_dt "
                    + "FROM assets a JOIN stations s ON s.stn_code = a.stn_code "
                    + "LEFT JOIN faults f ON f.asset_no = a.asset_no AND f.reportdt >= @start AND f.reportdt < @endNext";
            cmd.Parameters.AddWithValue("@start", start.Date);
            cmd.Parameters.AddWithValue("@endNext", end.Date.AddDays(1));
            if (priority != null) { sql += " AND f.priority = @prio"; cmd.Parameters.AddWithValue("@prio", priority); }
            if (state != null) { sql += " AND f.faultst = @st"; cmd.Parameters.AddWithValue("@st", state); }

            sql += " WHERE a.regdate <= @end";
            cmd.Parameters.AddWithValue("@end", end.Date);
            if (asset != null) { sql += " AND a.asset_no = @asset"; cmd.Parameters.AddWithValue("@asset", asset); }
            if (station != null) { sql += " AND a.stn_code = @stn"; cmd.Parameters.AddWithValue("@stn", station); }
            if (category != null) { sql += " AND a.assetype = @cat"; cmd.Parameters.AddWithValue("@cat", category); }

            sql += " GROUP BY a.asset_no, s.stn_code, s.stn_name, a.assetype, a.assetst"
                    + " HAVING COUNT(f.fault_no) >= @min ORDER BY n DESC, a.asset_no";
            cmd.Parameters.AddWithValue("@min", minimum);
            cmd.CommandText = sql;

            string line = new string('=', 120);
            Console.WriteLine("\n" + line);
            Console.WriteLine("REPORT 2: FAULT REPORTING BY ASSET   (" + MemberOwner + ")");
            Console.WriteLine($"Period: {start:yyyy-MM-dd} to {end:yyyy-MM-dd} (inclusive) | Date basis: faults.reportdt | Assets registered by {end:yyyy-MM-dd}");
            Console.WriteLine($"Filters: asset={OrAll(asset)}, station={OrAll(station)}, category={OrAll(category)}, "
                    + $"priority={OrAll(priority)}, state={OrAll(state)}, min reports={minimum}");
            Console.WriteLine(line);
            Console.WriteLine($"{"Asset",-10} {"Stn",-6} {"Station name",-22} {"Category",-10} {"Condition*",-13} {"Reports",7}  {"Earliest",-16} {"Latest",-16}");

            int rows = 0;
            long total = 0;
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    long n = r.GetInt64(5);
                    string first = r.IsDBNull(6) ? "" : InputHelper.Show(r.GetDateTime(6));
                    string last = r.IsDBNull(7) ? "" : InputHelper.Show(r.GetDateTime(7));
                    Console.WriteLine($"{r.GetString(0),-10} {r.GetString(1),-6} {InputHelper.Cut(r.GetString(2), 22),-22} "
                            + $"{r.GetString(3),-10} {r.GetString(4),-13} {n,7}  {first,-16} {last,-16}");
                    rows++;
                    total += n;
                }
            }

            Console.WriteLine(line);
            if (rows == 0)
            {
                Console.WriteLine(minimum > 0
                        ? "No asset has at least " + minimum + " matching report(s). Use a minimum of 0 to include zero-activity assets."
                        : $"No asset registered by {end:yyyy-MM-dd} matches the asset, station and category filters.");
            }
            else
            {
                Console.WriteLine(rows + " asset(s), " + total + " report(s).");
                Console.WriteLine("* Current asset condition. A zero count only means no reports were recorded.");
            }
        }

        private static bool AssetExists(MySqlConnection con, string assetNo)
        {
            using var cmd = new MySqlCommand("SELECT 1 FROM assets WHERE asset_no = @a", con);
            cmd.Parameters.AddWithValue("@a", assetNo);
            return cmd.ExecuteScalar() != null;
        }

        private static string? PickStation(MySqlConnection con)
        {
            var codes = new List<string>();
            var labels = new List<string>();
            using (var cmd = new MySqlCommand("SELECT stn_code, stn_name FROM stations ORDER BY stn_code", con))
            using (var r = cmd.ExecuteReader())
            {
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
