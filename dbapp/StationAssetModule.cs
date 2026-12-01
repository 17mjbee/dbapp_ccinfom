using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace dbapp
{
    public class StationAssetModule
    {
        private readonly MySqlConnection con;
        private MySqlTransaction? tx;

        private StationAssetModule(MySqlConnection con)
        {
            this.con = con;
        }

        private record LineInfo(string LineCode, string LineName);
        private record Station(string StnCode, string StnName, string LineCode, string LineName, string Address, string Contact);
        private record Asset(string AssetNo, string StnCode, string StnName, string Type,
                             string Location, string Condition, string Maker, string Model, DateTime RegDate);

        public static void Run(string connectionString)
        {
            using var con = new MySqlConnection(connectionString);
            con.Open();
            new StationAssetModule(con).Menu();
        }

        private void Menu()
        {
            while (true)
            {
                Console.WriteLine("\n=== STATION MANAGEMENT & ASSET REGISTRATION ===");
                try
                {
                    int choice = InputHelper.Menu(null, new[]
                    {
                        "View lines & stations",
                        "Add a new station",
                        "Update station details",
                        "Delete a station",
                        "Register a new asset",
                        "View / search assets",
                        "Update asset details / condition",
                        "Delete an erroneous asset",
                        "Report 1: Fault Reports by Station"
                    }, "Back");

                    switch (choice)
                    {
                        case 1: ViewLinesAndStations(); break;
                        case 2: CreateStation(); break;
                        case 3: UpdateStation(); break;
                        case 4: DeleteStation(); break;
                        case 5: RegisterAsset(); break;
                        case 6: SearchAssets(); break;
                        case 7: UpdateAsset(); break;
                        case 8: DeleteAsset(); break;
                        case 9: StationFaultReport.Run(con); break;
                        default: return;
                    }
                }
                catch (InputClosedException)
                {
                    return;
                }
                catch (MySqlException e)
                {
                    Rollback();
                    Console.WriteLine("Database error: " + e.Message + " (nothing was changed)");
                }
            }
        }

        // ===================== Lines & Stations =====================

        private void ViewLinesAndStations()
        {
            Console.WriteLine("\n--- Transit Lines ---");
            using (var cmd = Cmd("SELECT l.linecode, l.linename, COUNT(s.stn_code) "
                    + "FROM `lines` l LEFT JOIN stations s ON s.linecode = l.linecode "
                    + "GROUP BY l.linecode, l.linename ORDER BY l.linecode"))
            using (var r = cmd.ExecuteReader())
            {
                Console.WriteLine($"{"Code",-8} {"Line Name",-28} {"Stations",8}");
                while (r.Read())
                    Console.WriteLine($"{r.GetString(0),-8} {InputHelper.Cut(r.GetString(1), 28),-28} {r.GetInt64(2),8}");
            }

            Console.WriteLine("\n--- Stations ---");
            using (var cmd = Cmd("SELECT s.stn_code, s.stn_name, l.linecode, l.linename, COUNT(a.asset_no) "
                    + "FROM stations s JOIN `lines` l ON l.linecode = s.linecode "
                    + "LEFT JOIN assets a ON a.stn_code = s.stn_code "
                    + "GROUP BY s.stn_code, s.stn_name, l.linecode, l.linename ORDER BY s.stn_code"))
            using (var r = cmd.ExecuteReader())
            {
                if (!r.HasRows)
                {
                    Console.WriteLine("No stations registered.");
                    return;
                }
                Console.WriteLine($"{"Code",-8} {"Station Name",-26} {"Line",-24} {"Assets",6}");
                while (r.Read())
                {
                    string line = $"{r.GetString(2)} ({r.GetString(3)})";
                    Console.WriteLine($"{r.GetString(0),-8} {InputHelper.Cut(r.GetString(1), 26),-26} "
                            + $"{InputHelper.Cut(line, 24),-24} {r.GetInt64(4),6}");
                }
            }
        }

        private void CreateStation()
        {
            LineInfo? line = PickOrCreateLine();
            if (line == null) return;

            string code;
            while (true)
            {
                code = InputHelper.Text("Station code (e.g. ST-11): ", 10, true)!.ToUpperInvariant();
                if (Scalar("SELECT 1 FROM stations WHERE stn_code = @p0", code) == null) break;
                Console.WriteLine("  Station code '" + code + "' already exists.");
            }
            string name = InputHelper.Text("Station name: ", 100, true)!;
            string address = InputHelper.Text("Station address: ", 200, true)!;
            string contact = InputHelper.Text("Station contact info: ", 100, true)!;

            if (!InputHelper.Confirm($"Save station {code} ({name}) on {line.LineCode}? (y/n): ")) return;

            Begin();
            try
            {
                Exec("INSERT INTO stations (stn_code, stn_name, linecode, address, contact) VALUES (@p0, @p1, @p2, @p3, @p4)",
                        code, name, line.LineCode, address, contact);
                Commit();
                Console.WriteLine("Saved station " + code + ".");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        private void UpdateStation()
        {
            Station? snap = PickStation();
            if (snap == null) return;
            Station edit = snap;

            while (true)
            {
                Console.WriteLine($"\nEditing {edit.StnCode} (code cannot be changed)");
                int c = InputHelper.Menu(null, new[]
                {
                    "Station name : " + edit.StnName,
                    "Line         : " + edit.LineCode + " (" + edit.LineName + ")",
                    "Address      : " + edit.Address,
                    "Contact info : " + edit.Contact,
                    "SAVE"
                }, "Discard");

                switch (c)
                {
                    case 0: return;
                    case 1:
                        edit = edit with { StnName = InputHelper.Text("New station name: ", 100, true)! };
                        break;
                    case 2:
                        LineInfo? line = PickOrCreateLine();
                        if (line != null) edit = edit with { LineCode = line.LineCode, LineName = line.LineName };
                        break;
                    default:
                        if (edit == snap)
                        {
                            Console.WriteLine("Nothing changed.");
                            return;
                        }
                        Begin();
                        try
                        {
                            Station? current = LoadStations("s.stn_code = @p0 FOR UPDATE", snap.StnCode).FirstOrDefault();
                            if (current != snap)
                            {
                                Rollback();
                                Console.WriteLine("This station was modified by another user. Nothing saved.");
                                return;
                            }
                            Exec("UPDATE stations SET stn_name = @p0, linecode = @p1, address = @p2, contact = @p3 WHERE stn_code = @p4",
                                    edit.StnName, edit.LineCode, edit.Address, edit.Contact, edit.StnCode);
                            Commit();
                            Console.WriteLine("Saved.");
                        }
                        catch
                        {
                            Rollback();
                            throw;
                        }
                        return;
                }
            }
        }

        private void DeleteStation()
        {
            Station? snap = PickStation();
            if (snap == null) return;

            long assetCount = Convert.ToInt64(Scalar("SELECT COUNT(*) FROM assets WHERE stn_code = @p0", snap.StnCode) ?? 0);
            if (assetCount > 0)
            {
                Console.WriteLine($"Cannot delete {snap.StnCode}: {assetCount} asset(s) are still assigned to it.");
                return;
            }
            if (InputHelper.Line($"Type {snap.StnCode} to confirm deletion: ") != snap.StnCode)
            {
                Console.WriteLine("Not deleted.");
                return;
            }

            Begin();
            try
            {
                Exec("DELETE FROM stations WHERE stn_code = @p0", snap.StnCode);
                Commit();
                Console.WriteLine("Deleted " + snap.StnCode + ".");
            }
            catch (MySqlException e) when (e.Number == 1451)
            {
                Rollback();
                Console.WriteLine("Not deleted: assets reference this station.");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        // ===================== Assets =====================

        private void RegisterAsset()
        {
            Station? stn = PickStation();
            if (stn == null) return;

            string suggested = SuggestAssetNo(stn.StnCode);
            string assetNo;
            while (true)
            {
                string raw = InputHelper.Line($"Asset tag (Enter = {suggested}): ");
                assetNo = (raw.Length == 0 ? suggested : raw).ToUpperInvariant();
                if (assetNo.Length > 20)
                {
                    Console.WriteLine("  Max 20 characters.");
                    continue;
                }
                if (Scalar("SELECT 1 FROM assets WHERE asset_no = @p0", assetNo) == null) break;
                Console.WriteLine("  Asset tag '" + assetNo + "' already exists.");
            }

            string[] types = GetEnumValues("assets", "assetype", FaultModule.Categories);
            string[] states = GetEnumValues("assets", "assetst", new[] { "Operational", "UnderMaintenance", "Retired" });

            string type = InputHelper.EnumChoice("Equipment category:", types, false)!;
            string location = InputHelper.Text("Location within station: ", 120, true)!;
            string maker = InputHelper.Text("Equipment maker: ", 80, true)!;
            string model = InputHelper.Text("Equipment model: ", 80, true)!;
            string condition = InputHelper.EnumChoice("Initial condition:", states, false)!;

            DateTime regDate;
            while (true)
            {
                DateTime? d = InputHelper.Date("Registration date (yyyy-MM-dd, Enter = today): ", true);
                regDate = d ?? DateTime.Today;
                if (regDate.Date <= DateTime.Today) break;
                Console.WriteLine("  Registration date cannot be in the future.");
            }

            if (!InputHelper.Confirm($"Register {assetNo} ({type}) at {stn.StnCode} {stn.StnName}? (y/n): ")) return;

            Begin();
            try
            {
                Exec("INSERT INTO assets (asset_no, stn_code, assetype, location, assetst, regdate, maker, model) "
                        + "VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7)",
                        assetNo, stn.StnCode, type, location, condition, regDate.Date, maker, model);
                Commit();
                Console.WriteLine("Registered " + assetNo + ".");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        private void SearchAssets()
        {
            Console.WriteLine("(Press Enter to skip any filter)");
            string? tag = InputHelper.Text("Asset tag contains: ", 20, false);
            string? stn = InputHelper.Text("Station code/name contains: ", 100, false);
            string[] types = GetEnumValues("assets", "assetype", FaultModule.Categories);
            string[] states = GetEnumValues("assets", "assetst", new[] { "Operational", "UnderMaintenance", "Retired" });
            string? type = InputHelper.EnumChoice("Category:", types, true);
            string? state = InputHelper.EnumChoice("Condition:", states, true);

            string sql = "SELECT a.asset_no, a.stn_code, s.stn_name, a.assetype, a.location, a.assetst, a.regdate, a.maker, a.model "
                    + "FROM assets a JOIN stations s ON s.stn_code = a.stn_code WHERE 1=1";
            var p = new List<object?>();
            void Add(string cond, object val)
            {
                sql += " AND " + cond.Replace("?", "@p" + p.Count);
                p.Add(val);
            }
            if (tag != null) Add("a.asset_no LIKE ?", "%" + tag + "%");
            if (stn != null) Add("(s.stn_code LIKE ? OR s.stn_name LIKE ?)", "%" + stn + "%");
            if (type != null) Add("a.assetype = ?", type);
            if (state != null) Add("a.assetst = ?", state);
            sql += " ORDER BY a.stn_code, a.asset_no";

            List<Asset> rows = LoadAssets(sql, p.ToArray());
            if (rows.Count == 0)
            {
                Console.WriteLine("No matching assets found.");
                return;
            }

            Console.WriteLine($"{"#",-4} {"Asset",-12} {"Stn",-7} {"Station",-20} {"Category",-10} {"Condition",-16} {"Registered",-10}");
            for (int i = 0; i < rows.Count; i++)
            {
                Asset a = rows[i];
                Console.WriteLine($"{i + 1,-4} {a.AssetNo,-12} {a.StnCode,-7} {InputHelper.Cut(a.StnName, 20),-20} "
                        + $"{a.Type,-10} {a.Condition,-16} {a.RegDate:yyyy-MM-dd}");
            }

            int n = InputHelper.Number("Row to inspect (0 = back): ", 0, rows.Count);
            if (n > 0) ViewAsset(rows[n - 1]);
        }

        private void ViewAsset(Asset a)
        {
            long totalFaults = Convert.ToInt64(Scalar("SELECT COUNT(*) FROM faults WHERE asset_no = @p0", a.AssetNo) ?? 0);
            long openFaults = Convert.ToInt64(Scalar("SELECT COUNT(*) FROM faults WHERE asset_no = @p0 AND faultst IN ('Open','Assigned')", a.AssetNo) ?? 0);
            Console.WriteLine("\n--- " + a.AssetNo + " ---");
            Console.WriteLine($"Station    : {a.StnCode} - {a.StnName}");
            Console.WriteLine($"Category   : {a.Type}");
            Console.WriteLine($"Location   : {a.Location}");
            Console.WriteLine($"Maker      : {a.Maker}");
            Console.WriteLine($"Model      : {a.Model}");
            Console.WriteLine($"Condition  : {a.Condition}");
            Console.WriteLine($"Registered : {a.RegDate:yyyy-MM-dd}");
            Console.WriteLine($"Faults     : {totalFaults} total ({openFaults} unresolved)");
        }

        private void UpdateAsset()
        {
            Asset? snap = PickAsset();
            if (snap == null) return;
            Asset edit = snap;

            string[] types = GetEnumValues("assets", "assetype", FaultModule.Categories);
            string[] states = GetEnumValues("assets", "assetst", new[] { "Operational", "UnderMaintenance", "Retired" });

            while (true)
            {
                Console.WriteLine($"\nEditing {edit.AssetNo} (asset tag cannot be changed)");
                int c = InputHelper.Menu(null, new[]
                {
                    "Station    : " + edit.StnCode + " (" + edit.StnName + ")",
                    "Category   : " + edit.Type,
                    "Location   : " + edit.Location,
                    "Maker      : " + edit.Maker,
                    "Model      : " + edit.Model,
                    "Condition  : " + edit.Condition,
                    "SAVE"
                }, "Discard");

                switch (c)
                {
                    case 0: return;
                    case 1:
                        Station? stn = PickStation();
                        if (stn != null) edit = edit with { StnCode = stn.StnCode, StnName = stn.StnName };
                        break;
                    case 2:
                        edit = edit with { Type = InputHelper.EnumChoice("New category:", types, false)! };
                        break;
                    case 3:
                        edit = edit with { Location = InputHelper.Text("New location: ", 120, true)! };
                        break;
                    case 4:
                        edit = edit with { Condition = InputHelper.EnumChoice("New condition:", states, false)! };
                        break;
                    default:
                        if (edit == snap)
                        {
                            Console.WriteLine("Nothing changed.");
                            return;
                        }
                        SaveAssetUpdate(snap, edit);
                        return;
                }
            }
        }

        private void SaveAssetUpdate(Asset snap, Asset edit)
        {
            Begin();
            try
            {
                Asset? current = LoadAssets(
                    "SELECT a.asset_no, a.stn_code, s.stn_name, a.assetype, a.location, a.assetst, a.regdate, a.maker, a.model "
                    + "FROM assets a JOIN stations s ON s.stn_code = a.stn_code WHERE a.asset_no = @p0 FOR UPDATE",
                    snap.AssetNo).FirstOrDefault();

                if (current != snap)
                {
                    Rollback();
                    Console.WriteLine("This asset was modified by another user. Nothing saved.");
                    return;
                }

                if (edit.Condition == "Retired" && snap.Condition != "Retired")
                {
                    long openFaults = Convert.ToInt64(Scalar(
                        "SELECT COUNT(*) FROM faults WHERE asset_no = @p0 AND faultst IN ('Open','Assigned')", snap.AssetNo) ?? 0);
                    long activeOrders = Convert.ToInt64(Scalar(
                        "SELECT COUNT(*) FROM workorders WHERE asset_no = @p0 AND wostat IN ('Issued','InProgress','ReportedDone')", snap.AssetNo) ?? 0);

                    if (openFaults > 0 || activeOrders > 0)
                    {
                        Rollback();
                        Console.WriteLine($"Cannot retire {snap.AssetNo}: {openFaults} unresolved fault(s) and {activeOrders} active work order(s) remain.");
                        return;
                    }
                }

                Exec("UPDATE assets SET stn_code = @p0, assetype = @p1, location = @p2, assetst = @p3, maker = @p4, model = @p5 WHERE asset_no = @p6",
                        edit.StnCode, edit.Type, edit.Location, edit.Condition, edit.Maker, edit.Model, edit.AssetNo);
                Commit();
                Console.WriteLine("Saved.");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        private void DeleteAsset()
        {
            Asset? snap = PickAsset();
            if (snap == null) return;
            ViewAsset(snap);

            long faultCount = Convert.ToInt64(Scalar("SELECT COUNT(*) FROM faults WHERE asset_no = @p0", snap.AssetNo) ?? 0);
            long woCount = Convert.ToInt64(Scalar("SELECT COUNT(*) FROM workorders WHERE asset_no = @p0", snap.AssetNo) ?? 0);
            if (faultCount > 0 || woCount > 0)
            {
                Console.WriteLine("Cannot delete: asset has historical fault or work order records (set condition to Retired instead).");
                return;
            }

            if (InputHelper.Line($"Type {snap.AssetNo} to confirm deletion: ") != snap.AssetNo)
            {
                Console.WriteLine("Not deleted.");
                return;
            }

            Begin();
            try
            {
                Exec("DELETE FROM assets WHERE asset_no = @p0", snap.AssetNo);
                Commit();
                Console.WriteLine("Deleted " + snap.AssetNo + ".");
            }
            catch (MySqlException e) when (e.Number == 1451)
            {
                Rollback();
                Console.WriteLine("Not deleted: dependent records exist.");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        // ===================== Helpers =====================

        private LineInfo? PickOrCreateLine()
        {
            var lines = new List<LineInfo>();
            using (var cmd = Cmd("SELECT linecode, linename FROM `lines` ORDER BY linecode"))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read()) lines.Add(new LineInfo(r.GetString(0), r.GetString(1)));
            }

            var labels = lines.Select(l => $"{l.LineCode} - {l.LineName}").ToList();
            labels.Add("+ Add a new transit line");
            int n = InputHelper.Menu("Transit Line:", labels, "Back");
            if (n == 0) return null;
            if (n <= lines.Count) return lines[n - 1];

            string code;
            while (true)
            {
                code = InputHelper.Text("New line code (e.g. MRT-3): ", 10, true)!.ToUpperInvariant();
                if (Scalar("SELECT 1 FROM `lines` WHERE linecode = @p0", code) == null) break;
                Console.WriteLine("  Line code '" + code + "' already exists.");
            }
            string name = InputHelper.Text("New line name: ", 100, true)!;
            Exec("INSERT INTO `lines` (linecode, linename) VALUES (@p0, @p1)", code, name);
            return new LineInfo(code, name);
        }

        private Station? PickStation()
        {
            List<Station> list = LoadStations("1=1 ORDER BY s.stn_code");
            if (list.Count == 0)
            {
                Console.WriteLine("No stations available.");
                return null;
            }
            var labels = list.Select(s => $"{s.StnCode} - {s.StnName} [{s.LineCode}]").ToList();
            int n = InputHelper.Menu("Select Station:", labels, "Back");
            return n == 0 ? null : list[n - 1];
        }

        private Asset? PickAsset()
        {
            while (true)
            {
                string typed = InputHelper.Line("Asset tag (full or part, 0 = back): ");
                if (typed == "0") return null;
                if (typed.Length == 0) continue;

                List<Asset> list = LoadAssets(
                    "SELECT a.asset_no, a.stn_code, s.stn_name, a.assetype, a.location, a.assetst, a.regdate, a.maker, a.model "
                    + "FROM assets a JOIN stations s ON s.stn_code = a.stn_code "
                    + "WHERE a.asset_no LIKE @p0 ORDER BY a.asset_no LIMIT 51", "%" + typed + "%");

                foreach (Asset a in list) if (a.AssetNo.Equals(typed, StringComparison.OrdinalIgnoreCase)) return a;
                if (list.Count == 0) Console.WriteLine("  No match.");
                else if (list.Count == 1) return list[0];
                else if (list.Count > 50) Console.WriteLine("  Too many matches. Type more characters.");
                else
                {
                    var labels = list.Select(a => $"{a.AssetNo} | {a.Type} | {a.StnCode} {a.StnName} | {a.Condition}").ToList();
                    int n = InputHelper.Menu(null, labels, "Back");
                    if (n > 0) return list[n - 1];
                }
            }
        }

        private string SuggestAssetNo(string stnCode)
        {
            Match m = Regex.Match(stnCode, @"\d+");
            string prefix = m.Success ? $"AS-{m.Value}-" : "AS-";
            int max = 0;
            using (var cmd = Cmd("SELECT asset_no FROM assets WHERE asset_no LIKE @p0", prefix + "%"))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    string tail = r.GetString(0).Substring(prefix.Length);
                    if (int.TryParse(tail, out int n) && n > max) max = n;
                }
            }
            return $"{prefix}{max + 1:D3}";
        }

        private string[] GetEnumValues(string table, string column, string[] fallback)
        {
            object? raw = Scalar(
                "SELECT COLUMN_TYPE FROM INFORMATION_SCHEMA.COLUMNS "
                + "WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @p0 AND COLUMN_NAME = @p1",
                table, column);
            if (raw is string colType && colType.StartsWith("enum(", StringComparison.OrdinalIgnoreCase))
            {
                var matches = Regex.Matches(colType, @"'((?:[^']|'')*)'");
                if (matches.Count > 0)
                    return matches.Select(m => m.Groups[1].Value.Replace("''", "'")).ToArray();
            }
            return fallback;
        }

        private List<Station> LoadStations(string tail, params object?[] values)
        {
            var list = new List<Station>();
            using var cmd = Cmd("SELECT s.stn_code, s.stn_name, s.linecode, l.linename, s.address, s.contact "
                    + "FROM stations s JOIN `lines` l ON l.linecode = s.linecode WHERE " + tail, values);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new Station(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));
            return list;
        }

        private List<Asset> LoadAssets(string sql, params object?[] values)
        {
            var list = new List<Asset>();
            using var cmd = Cmd(sql, values);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new Asset(
                    r.GetString(0), r.GetString(1), r.GetString(2),
                    r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(7), r.GetString(8), r.GetDateTime(6)));
            }
            return list;
        }

        private MySqlCommand Cmd(string sql, params object?[] values)
        {
            var cmd = new MySqlCommand(sql, con, tx);
            for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
            return cmd;
        }

        private void Exec(string sql, params object?[] values)
        {
            using var cmd = Cmd(sql, values);
            cmd.ExecuteNonQuery();
        }

        private object? Scalar(string sql, params object?[] values)
        {
            using var cmd = Cmd(sql, values);
            object? v = cmd.ExecuteScalar();
            return v is DBNull ? null : v;
        }

        private void Begin() => tx = con.BeginTransaction();
        private void Commit() { tx?.Commit(); tx = null; }
        private void Rollback() { try { tx?.Rollback(); } catch (MySqlException) { } tx = null; }
    }
}