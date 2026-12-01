using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace dbapp
{
    public class FaultModule
    {
        // Must match the ENUMs in the creation script.
        public static readonly string[] Priorities = { "Low", "Normal", "High", "Urgent" };
        public static readonly string[] FaultStates = { "Open", "Assigned", "Resolved", "Cancelled" };
        public static readonly string[] Categories = { "Elevator", "Escalator", "Pump", "Lighting", "HVAC" };

        private readonly MySqlConnection con;
        private MySqlTransaction? tx;   // set while a save is in progress

        private FaultModule(MySqlConnection con)
        {
            this.con = con;
        }

        private class Asset
        {
            public string AssetNo = "", StnCode = "", StnName = "", Type = "", Location = "", Condition = "";
            public DateTime RegDate;
        }

        /// <summary>A fault row. Being a record, == compares every field (used to detect changes by another user).</summary>
        private record Fault(string FaultNo, string AssetNo, DateTime ReportDt, string Reporter, string Symptoms,
                             string Priority, string State, DateTime? Resolve, string? Remarks);

        private class Order
        {
            public string WoNo = "", AssetNo = "", Type = "", Status = "";
            public DateTime IssueDt;
            public DateTime? CloseDt;
            public bool Accepted; // has an Accepted verification at its closure time
        }

        // ===================== Main menu =====================

        public static void Run(string connectionString)
        {
            using var con = new MySqlConnection(connectionString);
            con.Open();
            new FaultModule(con).Menu();
        }

        private void Menu()
        {
            while (true)
            {
                Console.WriteLine("\n=== FAULT REPORTING & RESOLUTION REVIEW ===");
                try
                {
                    int choice = InputHelper.Menu(null, new[] { "Report a new fault", "View a fault", "Correct fault details",
                        "Change fault state", "Delete an erroneous fault", "Search faults",
                        "Report 2: Fault Reporting by Asset" }, "Back");
                    switch (choice)
                    {
                        case 1: CreateFault(); break;
                        case 2: ViewFault(PickFault()); break;
                        case 3: UpdateFault(); break;
                        case 4: ChangeState(); break;
                        case 5: DeleteFault(); break;
                        case 6: SearchFaults(); break;
                        case 7: FaultReport.Run(con); break;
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

        // ===================== Create =====================

        private void CreateFault()
        {
            Asset? a = SelectAsset();
            if (a == null) return;

            List<Fault> open = LoadFaults("SELECT * FROM faults WHERE asset_no = @p0 AND faultst IN ('Open','Assigned') "
                    + "ORDER BY reportdt DESC", a.AssetNo);
            if (open.Count > 0)
            {
                Console.WriteLine("This asset already has unresolved faults:");
                PrintFaults(open, false);
                if (!InputHelper.Confirm("Is this a SEPARATE new occurrence? (y/n): ")) return;
            }

            DateTime reportDt;
            while (true)
            {
                reportDt = InputHelper.DateTimeValue("Report time (yyyy-MM-dd HH:mm, Enter = now): ", true);
                string? err = CheckReportTime(reportDt, a.RegDate, null, null);
                if (err == null) break;
                Console.WriteLine("  " + err);
            }
            string reporter = InputHelper.Text("Reporter: ", 120, true)!;
            string symptoms = InputHelper.Text("Symptoms: ", 500, true)!;
            string priority = InputHelper.EnumChoice("Priority:", Priorities, false)!;
            string? remarks = InputHelper.Text("Remarks (optional): ", 500, false);
            if (!InputHelper.Confirm("Save this fault? (y/n): ")) return;

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    Begin();
                    string? cond = Scalar("SELECT assetst FROM assets WHERE asset_no = @p0 FOR UPDATE", a.AssetNo) as string;
                    if (cond == null || cond == "Retired")
                    {
                        Rollback();
                        Console.WriteLine("Asset no longer exists or is Retired. Not saved.");
                        return;
                    }
                    string faultNo = NextFaultNo(reportDt.Year);
                    Exec("INSERT INTO faults (fault_no, asset_no, reportdt, reporter, symptoms, priority, faultst, resolve, remarks) "
                            + "VALUES (@p0,@p1,@p2,@p3,@p4,@p5,'Open',NULL,@p6)",
                            faultNo, a.AssetNo, reportDt, reporter, symptoms, priority, remarks);
                    Commit();
                    Console.WriteLine("Saved as " + faultNo + " (Open).");
                    return;
                }
                catch (MySqlException e)
                {
                    Rollback();
                    if (e.Number != 1062 || attempt == 3) throw; // 1062 = duplicate key, retry
                }
            }
        }

        /// <summary>Next reference like FR-2026-00448. FOR UPDATE makes simultaneous creators wait.</summary>
        private string NextFaultNo(int year)
        {
            int max = 0;
            using (var cmd = Cmd("SELECT fault_no FROM faults WHERE fault_no LIKE 'FR-____-%' FOR UPDATE"))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    if (int.TryParse(r.GetString(0).Substring(8), out int n) && n > max) max = n;
                }
            }
            return $"FR-{year}-{max + 1:D5}";
        }

        // ===================== Read =====================

        private void ViewFault(Fault? f)
        {
            if (f == null) return;
            Asset? a = FindAsset(f.AssetNo);
            Console.WriteLine("\n--- " + f.FaultNo + " ---");
            if (a != null)
            {
                Console.WriteLine($"Asset    : {a.AssetNo} | {a.Type} | {a.Location} | {a.StnCode} {a.StnName} | condition: {a.Condition}");
            }
            Console.WriteLine("Reported : " + InputHelper.Show(f.ReportDt) + " by " + f.Reporter);
            Console.WriteLine("Symptoms : " + f.Symptoms);
            Console.WriteLine($"Priority : {f.Priority} | State: {f.State} | Resolved: {InputHelper.Show(f.Resolve)}");
            Console.WriteLine("Remarks  : " + (f.Remarks ?? "-"));
            PrintOrders(LoadOrders(f.FaultNo, false));
        }

        // ===================== Update (corrections) =====================

        private void UpdateFault()
        {
            Fault? snap = PickFault();
            if (snap == null) return;
            Asset? a = FindAsset(snap.AssetNo);
            Fault edit = snap;

            while (true)
            {
                Console.WriteLine("\nEditing " + edit.FaultNo + " (asset and state cannot be changed here)");
                int c = InputHelper.Menu(null, new[] {
                    "Reporter    : " + edit.Reporter,
                    "Symptoms    : " + InputHelper.Cut(edit.Symptoms, 60),
                    "Priority    : " + edit.Priority,
                    "Report time : " + InputHelper.Show(edit.ReportDt),
                    "Remarks     : " + InputHelper.Cut(edit.Remarks, 60),
                    "SAVE" }, "Discard");
                switch (c)
                {
                    case 0: return;
                    case 1: edit = edit with { Reporter = InputHelper.Text("New reporter: ", 120, true)! }; break;
                    case 2: edit = edit with { Symptoms = InputHelper.Text("New symptoms: ", 500, true)! }; break;
                    case 3: edit = edit with { Priority = InputHelper.EnumChoice("New priority:", Priorities, false)! }; break;
                    case 4:
                    {
                        DateTime t = InputHelper.DateTimeValue("New report time (yyyy-MM-dd HH:mm): ", false);
                        string? err = CheckReportTime(t, a?.RegDate, edit.Resolve, EarliestOrderIssue(edit.FaultNo));
                        if (err != null) Console.WriteLine("  " + err);
                        else edit = edit with { ReportDt = t };
                        break;
                    }
                    case 5:
                    {
                        string s = InputHelper.Line("New remarks (Enter = keep, '-' = clear): ");
                        if (s == "-" && edit.State == "Cancelled") Console.WriteLine("  A cancelled fault must keep its remarks.");
                        else if (s == "-") edit = edit with { Remarks = null };
                        else if (s.Length > 500) Console.WriteLine("  Max 500 characters.");
                        else if (s.Length > 0) edit = edit with { Remarks = s };
                        break;
                    }
                    default:
                        if (edit == snap)
                        {
                            Console.WriteLine("Nothing changed.");
                            return;
                        }
                        SaveCorrections(snap, edit, a);
                        return;
                }
            }
        }

        private void SaveCorrections(Fault snap, Fault edit, Asset? a)
        {
            try
            {
                Begin();
                if (!StillSame(snap)) return;
                string? err = CheckReportTime(edit.ReportDt, a?.RegDate, snap.Resolve, EarliestOrderIssue(snap.FaultNo));
                if (err != null)
                {
                    Rollback();
                    Console.WriteLine("Not saved: " + err);
                    return;
                }
                Exec("UPDATE faults SET reporter=@p0, symptoms=@p1, priority=@p2, reportdt=@p3, remarks=@p4 WHERE fault_no=@p5",
                        edit.Reporter, edit.Symptoms, edit.Priority, edit.ReportDt, edit.Remarks, edit.FaultNo);
                Commit();
                Console.WriteLine("Saved.");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        // ===================== State changes =====================

        private void ChangeState()
        {
            Fault? snap = PickFault();
            if (snap == null) return;
            Console.WriteLine(snap.FaultNo + " is " + snap.State);
            if (snap.State == "Resolved" || snap.State == "Cancelled")
            {
                Console.WriteLine("Closed faults are not reopened. Report a recurrence as a new fault.");
                return;
            }
            PrintOrders(LoadOrders(snap.FaultNo, false));

            bool isOpen = snap.State == "Open";
            int c = InputHelper.Menu("Action:", new[] { isOpen ? "Mark as Assigned" : "Return to Open", "Resolve", "Cancel" }, "Back");
            if (c == 1 && isOpen) Assign(snap);
            else if (c == 1) BackToOpen(snap);
            else if (c == 2) Resolve(snap);
            else if (c == 3) Cancel(snap);
        }

        private void Assign(Fault snap)
        {
            Transition(snap, "Assigned", null, snap.Remarks, orders =>
                    orders.All(o => o.Status == "Cancelled")
                            ? "no active work order is linked. Issue one in the Work Orders module first." : null);
        }

        private void BackToOpen(Fault snap)
        {
            Transition(snap, "Open", null, snap.Remarks, orders =>
                    orders.Any(o => IsOutstanding(o.Status)) ? "linked work orders are still active." : null);
        }

        private void Resolve(Fault snap)
        {
            List<Order> orders = LoadOrders(snap.FaultNo, false);
            string? problem = ResolutionProblem(snap, orders);
            if (problem != null)
            {
                Console.WriteLine("Cannot resolve: " + problem);
                return;
            }
            DateTime lastClose = LatestClosure(orders);
            DateTime at;
            while (true)
            {
                at = InputHelper.DateTimeValue("Resolution time (yyyy-MM-dd HH:mm, Enter = now): ", true);
                if (at > DateTime.Now) Console.WriteLine("  Cannot be in the future.");
                else if (at < snap.ReportDt) Console.WriteLine("  Cannot be before the report time.");
                else if (at < lastClose) Console.WriteLine("  Cannot be before the last closure (" + InputHelper.Full(lastClose) + ").");
                else break;
            }
            string? note = InputHelper.Text("Resolution remark (optional): ", 400, false);
            string? remarks = AppendRemark(snap.Remarks, note == null ? null : "Resolution: " + note);
            if (remarks != null && remarks.Length > 500)
            {
                Console.WriteLine("Remarks would exceed 500 characters. Not saved.");
                return;
            }
            if (!InputHelper.Confirm("Resolve " + snap.FaultNo + "? (y/n): ")) return;

            Transition(snap, "Resolved", at, remarks, fresh =>
            {
                string? p = ResolutionProblem(snap, fresh);
                if (p != null) return p;
                return at < LatestClosure(fresh) ? "a linked order was closed after the resolution time." : null;
            });
        }

        private void Cancel(Fault snap)
        {
            string? problem = CancelProblem(LoadOrders(snap.FaultNo, false));
            if (problem != null)
            {
                Console.WriteLine("Cannot cancel: " + problem);
                return;
            }
            string reason = InputHelper.Text("Reason (e.g. duplicate of FR-...): ", 400, true)!;
            string remarks = AppendRemark(snap.Remarks, "Cancelled: " + reason)!;
            if (remarks.Length > 500)
            {
                Console.WriteLine("Remarks would exceed 500 characters. Not saved.");
                return;
            }
            if (!InputHelper.Confirm("Cancel " + snap.FaultNo + "? (y/n): ")) return;
            Transition(snap, "Cancelled", null, remarks, CancelProblem);
        }

        private static string? ResolutionProblem(Fault f, List<Order> orders)
        {
            if (orders.Count == 0) return "no corrective work order is linked (cancel it instead if it was an error).";
            int closed = 0;
            foreach (Order o in orders)
            {
                if (o.Type != "Corrective" || o.AssetNo != f.AssetNo)
                    return o.WoNo + " is not a corrective order on asset " + f.AssetNo + ".";
                if (IsOutstanding(o.Status)) return o.WoNo + " is still " + o.Status + ".";
                if (o.Status == "Closed")
                {
                    if (!o.Accepted) return o.WoNo + " is Closed without an Accepted verification.";
                    closed++;
                }
            }
            return closed == 0 ? "all linked orders are Cancelled." : null;
        }

        private static string? CancelProblem(List<Order> orders)
        {
            foreach (Order o in orders)
            {
                if (o.Status != "Cancelled") return o.WoNo + " (" + o.Status + ") must be cancelled first.";
            }
            return null;
        }

        /// <summary>Locks the fault and its orders, re-checks the rule, then saves the new state.</summary>
        private void Transition(Fault snap, string newState, DateTime? resolveAt, string? remarks, Func<List<Order>, string?> rule)
        {
            try
            {
                Begin();
                if (!StillSame(snap)) return;
                string? problem = rule(LoadOrders(snap.FaultNo, true));
                if (problem != null)
                {
                    Rollback();
                    Console.WriteLine("Not saved: " + problem);
                    return;
                }
                Exec("UPDATE faults SET faultst=@p0, resolve=@p1, remarks=@p2 WHERE fault_no=@p3",
                        newState, resolveAt, remarks, snap.FaultNo);
                Commit();
                Console.WriteLine(snap.FaultNo + " is now " + newState + ".");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        // ===================== Delete =====================

        private void DeleteFault()
        {
            Console.WriteLine("Only Open faults with no work orders can be deleted (real duplicates should be Cancelled).");
            Fault? snap = PickFault();
            if (snap == null) return;
            ViewFault(snap);
            string? block = DeleteProblem(snap);
            if (block != null)
            {
                Console.WriteLine("Cannot delete: " + block);
                return;
            }
            if (InputHelper.Line("Type " + snap.FaultNo + " to confirm it is a verified ERRONEOUS entry and delete it: ") != snap.FaultNo)
            {
                Console.WriteLine("Not deleted.");
                return;
            }
            try
            {
                Begin();
                if (!StillSame(snap)) return;
                Exec("DELETE FROM faults WHERE fault_no = @p0", snap.FaultNo);
                Commit();
                Console.WriteLine("Deleted " + snap.FaultNo + ".");
            }
            catch (MySqlException e) when (e.Number == 1451) // 1451 = foreign key in use
            {
                Rollback();
                Console.WriteLine("Not deleted: work orders now reference this fault.");
            }
            catch
            {
                Rollback();
                throw;
            }
        }

        private string? DeleteProblem(Fault f)
        {
            if (LoadOrders(f.FaultNo, false).Count > 0) return "work orders depend on this fault. Cancel it instead.";
            if (f.State != "Open") return "the fault is " + f.State + ". Only Open faults can be deleted.";
            return null;
        }

        // ===================== Search =====================

        private void SearchFaults()
        {
            Console.WriteLine("(Press Enter to skip any field)");
            string? reference = InputHelper.Text("Fault reference contains: ", 24, false);
            string? asset = InputHelper.Text("Asset tag contains: ", 20, false);
            string? station = InputHelper.Text("Station code/name contains: ", 100, false);
            DateTime? from, to;
            while (true)
            {
                from = InputHelper.Date("From date (yyyy-MM-dd): ", true);
                to = InputHelper.Date("To date (yyyy-MM-dd): ", true);
                if (from == null || to == null || from <= to) break;
                Console.WriteLine("  'From' cannot be after 'to'.");
            }
            string? reporter = InputHelper.Text("Reporter contains: ", 120, false);
            string? priority = InputHelper.EnumChoice("Priority:", Priorities, true);
            string? state = InputHelper.EnumChoice("State:", FaultStates, true);

            string sql = "SELECT f.*, s.stn_code AS station FROM faults f JOIN assets a ON a.asset_no = f.asset_no "
                    + "JOIN stations s ON s.stn_code = a.stn_code WHERE 1=1";
            var p = new List<object?>();
            void Add(string condition, object value)
            {
                sql += " AND " + condition.Replace("?", "@p" + p.Count);
                p.Add(value);
            }
            if (reference != null) Add("f.fault_no LIKE ?", "%" + reference + "%");
            if (asset != null) Add("f.asset_no LIKE ?", "%" + asset + "%");
            if (station != null) Add("(s.stn_code LIKE ? OR s.stn_name LIKE ?)", "%" + station + "%");
            if (from != null) Add("f.reportdt >= ?", from.Value.Date);
            if (to != null) Add("f.reportdt < ?", to.Value.Date.AddDays(1));
            if (reporter != null) Add("f.reporter LIKE ?", "%" + reporter + "%");
            if (priority != null) Add("f.priority = ?", priority);
            if (state != null) Add("f.faultst = ?", state);
            sql += " ORDER BY f.reportdt DESC, f.fault_no";

            var rows = new List<Fault>();
            var stations = new List<string>();
            using (var cmd = Cmd(sql, p.ToArray()))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    rows.Add(ReadFault(r));
                    stations.Add(r.GetString(r.GetOrdinal("station")));
                }
            }
            if (rows.Count == 0)
            {
                Console.WriteLine("No matching faults (this is not proof the equipment is healthy).");
                return;
            }
            Console.WriteLine($"{"#",-4} {"Fault",-14} {"Asset",-10} {"Stn",-6} {"Reported",-16} {"Prio",-7} {"State",-9} {"Resolved",-16} Symptoms");
            for (int i = 0; i < rows.Count; i++)
            {
                Fault f = rows[i];
                Console.WriteLine($"{i + 1,-4} {f.FaultNo,-14} {f.AssetNo,-10} {stations[i],-6} {InputHelper.Show(f.ReportDt),-16} "
                        + $"{f.Priority,-7} {f.State,-9} {(f.Resolve == null ? "" : InputHelper.Show(f.Resolve)),-16} {InputHelper.Cut(f.Symptoms, 40)}");
            }
            int n = InputHelper.Number("Row to open (0 = back): ", 0, rows.Count);
            if (n > 0) ViewFault(rows[n - 1]);
        }

        // ===================== Selection helpers =====================

        /// <summary>Type an asset tag (full or part) or browse by station. Retired assets are excluded.</summary>
        private Asset? SelectAsset()
        {
            if (Scalar("SELECT 1 FROM assets WHERE assetst <> 'Retired' LIMIT 1") == null)
            {
                Console.WriteLine("No eligible (non-retired) assets are registered. A fault cannot be created.");
                return null;
            }
            while (true)
            {
                string typed = InputHelper.Line("Asset tag (Enter = browse by station, 0 = back): ");
                if (typed == "0") return null;
                List<Asset> list;
                if (typed.Length == 0)
                {
                    string? stn = PickStation();
                    if (stn == null) continue;
                    list = LoadAssets("a.stn_code = @p0 AND a.assetst <> 'Retired'", stn);
                }
                else
                {
                    list = LoadAssets("a.asset_no LIKE @p0 AND a.assetst <> 'Retired'", "%" + typed + "%");
                    foreach (Asset a in list) if (a.AssetNo == typed) return a;
                }
                if (list.Count == 0)
                {
                    Console.WriteLine("  No eligible (non-retired) asset found.");
                    continue;
                }
                if (list.Count == 1) return list[0];
                var labels = list.Select(a => $"{a.AssetNo} | {a.Type} | {a.StnCode} {a.StnName} | {a.Location} | {a.Condition}").ToList();
                int n = InputHelper.Menu(null, labels, "Back");
                if (n > 0) return list[n - 1];
            }
        }

        private string? PickStation()
        {
            var codes = new List<string>();
            var labels = new List<string>();
            using (var cmd = Cmd("SELECT s.stn_code, s.stn_name FROM stations s WHERE EXISTS (SELECT 1 FROM assets a "
                    + "WHERE a.stn_code = s.stn_code AND a.assetst <> 'Retired') ORDER BY s.stn_code"))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    codes.Add(r.GetString(0));
                    labels.Add(r.GetString(0) + " " + r.GetString(1));
                }
            }
            int n = InputHelper.Menu("Stations:", labels, "Back");
            return n == 0 ? null : codes[n - 1];
        }

        /// <summary>Find a fault by full or partial reference.</summary>
        private Fault? PickFault()
        {
            while (true)
            {
                string typed = InputHelper.Line("Fault reference (full or part, 0 = back): ");
                if (typed == "0") return null;
                if (typed.Length == 0) continue;
                List<Fault> list = LoadFaults("SELECT * FROM faults WHERE fault_no LIKE @p0 "
                        + "ORDER BY reportdt DESC, fault_no LIMIT 51", "%" + typed + "%");
                foreach (Fault f in list) if (f.FaultNo == typed) return f;
                if (list.Count == 0)
                {
                    Console.WriteLine("  No match.");
                }
                else if (list.Count == 1)
                {
                    return list[0];
                }
                else if (list.Count > 50)
                {
                    Console.WriteLine("  Too many matches. Type more of the reference.");
                }
                else
                {
                    PrintFaults(list, true);
                    int n = InputHelper.Number("Row (0 = back): ", 0, list.Count);
                    if (n > 0) return list[n - 1];
                }
            }
        }

        // ===================== Database helpers =====================

        /// <summary>Command with parameters @p0, @p1, ... (null becomes SQL NULL). Joins the open transaction, if any.</summary>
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

        private void Commit()
        {
            tx?.Commit();
            tx = null;
        }

        private void Rollback()
        {
            try { tx?.Rollback(); } catch (MySqlException) { }
            tx = null;
        }

        /// <summary>Inside a transaction: locks the fault and checks nobody changed it. Rolls back if they did.</summary>
        private bool StillSame(Fault snap)
        {
            List<Fault> l = LoadFaults("SELECT * FROM faults WHERE fault_no = @p0 FOR UPDATE", snap.FaultNo);
            if (l.Count > 0 && l[0] == snap) return true;
            Rollback();
            Console.WriteLine("This fault was changed by another user. Nothing saved; please reload.");
            return false;
        }

        private Asset? FindAsset(string assetNo) => LoadAssets("a.asset_no = @p0", assetNo).FirstOrDefault();

        private List<Asset> LoadAssets(string where, string param)
        {
            var list = new List<Asset>();
            using var cmd = Cmd("SELECT a.asset_no, a.stn_code, s.stn_name, a.assetype, a.location, a.assetst, a.regdate "
                    + "FROM assets a JOIN stations s ON s.stn_code = a.stn_code WHERE " + where
                    + " ORDER BY a.stn_code, a.asset_no", param);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new Asset
                {
                    AssetNo = r.GetString(0),
                    StnCode = r.GetString(1),
                    StnName = r.GetString(2),
                    Type = r.GetString(3),
                    Location = r.GetString(4),
                    Condition = r.GetString(5),
                    RegDate = r.GetDateTime(6)
                });
            }
            return list;
        }

        private List<Fault> LoadFaults(string sql, params object?[] values)
        {
            var list = new List<Fault>();
            using var cmd = Cmd(sql, values);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadFault(r));
            return list;
        }

        private static Fault ReadFault(MySqlDataReader r)
        {
            int resolve = r.GetOrdinal("resolve"), remarks = r.GetOrdinal("remarks");
            return new Fault(
                    r.GetString(r.GetOrdinal("fault_no")),
                    r.GetString(r.GetOrdinal("asset_no")),
                    r.GetDateTime(r.GetOrdinal("reportdt")),
                    r.GetString(r.GetOrdinal("reporter")),
                    r.GetString(r.GetOrdinal("symptoms")),
                    r.GetString(r.GetOrdinal("priority")),
                    r.GetString(r.GetOrdinal("faultst")),
                    r.IsDBNull(resolve) ? null : r.GetDateTime(resolve),
                    r.IsDBNull(remarks) ? null : r.GetString(remarks));
        }

        private List<Order> LoadOrders(string faultNo, bool lockRows)
        {
            var list = new List<Order>();
            string sql = "SELECT w.wo_no, w.asset_no, w.wotype, w.wostat, w.issuedt, w.closedt, "
                    + "EXISTS (SELECT 1 FROM verifications v WHERE v.wo_no = w.wo_no "
                    + "AND v.verdict = 'Accepted' AND v.verdate = w.closedt) AS accepted "
                    + "FROM workorders w WHERE w.fault_no = @p0 ORDER BY w.issuedt, w.wo_no" + (lockRows ? " FOR UPDATE" : "");
            using var cmd = Cmd(sql, faultNo);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new Order
                {
                    WoNo = r.GetString(0),
                    AssetNo = r.GetString(1),
                    Type = r.GetString(2),
                    Status = r.GetString(3),
                    IssueDt = r.GetDateTime(4),
                    CloseDt = r.IsDBNull(5) ? null : r.GetDateTime(5),
                    Accepted = Convert.ToInt64(r.GetValue(6)) == 1
                });
            }
            return list;
        }

        private DateTime? EarliestOrderIssue(string faultNo)
        {
            object? v = Scalar("SELECT MIN(issuedt) FROM workorders WHERE fault_no = @p0", faultNo);
            return v == null ? null : Convert.ToDateTime(v);
        }

        // ===================== Rules and printing =====================

        /// <summary>Report time: not in the future, not before asset registration, not after resolution or first order.</summary>
        private static string? CheckReportTime(DateTime t, DateTime? regDate, DateTime? resolvedAt, DateTime? firstIssue)
        {
            if (t > DateTime.Now) return "Report time cannot be in the future.";
            if (regDate != null && t.Date < regDate.Value.Date) return $"Report time is before asset registration ({regDate:yyyy-MM-dd}).";
            if (resolvedAt != null && t > resolvedAt) return "Report time is after the resolution time.";
            if (firstIssue != null && t > firstIssue) return "Report time is after its first work order was issued.";
            return null;
        }

        private static bool IsOutstanding(string status) =>
            status == "Issued" || status == "InProgress" || status == "ReportedDone";

        private static DateTime LatestClosure(List<Order> orders)
        {
            DateTime max = DateTime.MinValue;
            foreach (Order o in orders)
            {
                if (o.Status == "Closed" && o.CloseDt != null && o.CloseDt.Value > max) max = o.CloseDt.Value;
            }
            return max;
        }

        private static string? AppendRemark(string? existing, string? addition)
        {
            if (addition == null) return existing;
            return string.IsNullOrEmpty(existing) ? addition : existing + " | " + addition;
        }

        private static void PrintFaults(List<Fault> list, bool numbered)
        {
            Console.WriteLine($"{"#",-4} {"Fault",-14} {"Asset",-10} {"Reported",-16} {"Prio",-7} {"State",-9} Symptoms");
            for (int i = 0; i < list.Count; i++)
            {
                Fault f = list[i];
                string num = numbered ? (i + 1).ToString() : "-";
                Console.WriteLine($"{num,-4} {f.FaultNo,-14} {f.AssetNo,-10} {InputHelper.Show(f.ReportDt),-16} {f.Priority,-7} {f.State,-9} {InputHelper.Cut(f.Symptoms, 45)}");
            }
        }

        private static void PrintOrders(List<Order> list)
        {
            if (list.Count == 0)
            {
                Console.WriteLine("Linked work orders: none");
                return;
            }
            Console.WriteLine($"  {"Order",-14} {"Type",-11} {"Status",-13} {"Issued",-16} {"Closed",-16} Accepted");
            foreach (Order o in list)
            {
                string accepted = o.Status == "Closed" ? (o.Accepted ? "yes" : "NO") : "-";
                Console.WriteLine($"  {o.WoNo,-14} {o.Type,-11} {o.Status,-13} {InputHelper.Show(o.IssueDt),-16} {InputHelper.Show(o.CloseDt),-16} {accepted}");
            }
        }
    }
}
