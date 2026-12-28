using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Inventor;

namespace ModeledThreads
{
    public class ThreadForm : Form
    {
        readonly Inventor.Application app; readonly PartDocument doc; readonly ThreadEngine engine; readonly ThreadTableQuery table;
        InteractionEvents ie; SelectEvents se; bool closing, filling; List<Target> targets = new List<Target>(); Target plain;
        readonly KeyHook keys;

        readonly ListView list = new ListView { View = System.Windows.Forms.View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, Dock = DockStyle.Fill, Height = 130 };
        readonly Label hint = new Label { AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 3, 3, 8) };
        readonly ComboBox type = Combo(), size = Combo(), desig = Combo(), cls = Combo();
        readonly CheckBox left = Check("Left-hand"), flip = Check("Start from the other end"), chamfer = Check("Lead-in chamfer"), undercut = Check("Thread undercut");
        readonly System.Windows.Forms.TextBox length = new System.Windows.Forms.TextBox { Width = 110 }, clear = new System.Windows.Forms.TextBox { Width = 110, Text = "0" }, width = new System.Windows.Forms.TextBox { Width = 110 };
        readonly GroupBox manual = Group("Thread for faces without one"), shaft = Group("Shaft options");
        readonly Button ok = new Button { Text = "OK", Width = 88, Height = 28 }, cancel = new Button { Text = "Cancel", Width = 88, Height = 28 };

        static ComboBox Combo() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, DropDownWidth = 260 }; }
        static CheckBox Check(string t) { return new CheckBox { Text = t, AutoSize = true }; }
        static GroupBox Group(string t) { return new GroupBox { Text = t, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 6) }; }
        static TableLayoutPanel Grid(params Control[] c)
        {
            var g = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150)); g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foreach (var x in c) { if (x is Label) x.Anchor = AnchorStyles.Left; g.Controls.Add(x); }
            return g;
        }
        static Label L(string t) { return new Label { Text = t, AutoSize = true }; }

        public ThreadForm(Inventor.Application app, PartDocument doc)
        {
            this.app = app; this.doc = doc; engine = new ThreadEngine(app, doc); table = app.GeneralOptions.ThreadTableQuery;
            Text = "Model Threads"; Font = SystemFonts.MessageBoxFont; AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = false; ShowIcon = false;
            StartPosition = FormStartPosition.Manual; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            AcceptButton = ok; CancelButton = cancel;
            list.Columns.Add("Thread", 190); list.Columns.Add("On", 60); list.Columns.Add("Diameter", 90); list.Columns.Add("Length", 85);

            var all = new Button { Text = "Add all tapped holes and threads", AutoSize = true, Height = 28 }; var none = new Button { Text = "Clear", AutoSize = true, Height = 28 };
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false }; bar.Controls.Add(all); bar.Controls.Add(none);
            manual.Controls.Add(Grid(L("Type"), type, L("Size"), size, L("Designation"), desig, L("Class"), cls, L(""), left));
            shaft.Controls.Add(Grid(chamfer, undercut, L("Undercut width"), width));
            var opt = Grid(L("Length"), length, L("Radial clearance"), clear, flip);
            foreach (var c in new[] { chamfer, undercut, flip }) ((TableLayoutPanel)c.Parent).SetColumnSpan(c, 2);
            var okbar = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill }; okbar.Controls.Add(cancel); okbar.Controls.Add(ok);
            var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 450));
            foreach (Control c in new Control[] { hint, list, bar, manual, opt, shaft, okbar }) root.Controls.Add(c);
            Controls.Add(root);
            var tip = new ToolTip();
            tip.SetToolTip(length, "Leave blank to use the depth set in the hole, or the full length"); tip.SetToolTip(clear, "Extra gap for 3D printed threads. 0 = nominal"); tip.SetToolTip(width, "Leave blank for 3 x pitch");

            all.Click += (s, e) => Guard(() => { AddFaces(engine.AllThreadedFaces()); }); none.Click += (s, e) => Guard(() => { se.ResetSelections(); Refill(); });
            type.SelectedIndexChanged += (s, e) => { if (!filling) Guard(FillSizes); }; size.SelectedIndexChanged += (s, e) => { if (!filling) Guard(FillDesignations); };
            desig.SelectedIndexChanged += (s, e) => { if (!filling) Guard(FillClasses); };
            undercut.CheckedChanged += (s, e) => width.Enabled = undercut.Checked; width.Enabled = false;
            ok.Click += (s, e) => Run(); cancel.Click += (s, e) => Close();
            keys = new KeyHook(this);
        }

        // ------------------------------------------------------------ picking

        public void Begin()
        {
            var pre = new List<Face>();
            foreach (object o in doc.SelectSet)
            {
                var f = o as Face; if (f != null) { pre.Add(f); continue; }
                var h = o as HoleFeature; if (h != null) { foreach (Face x in h.SideFaces) if (ThreadEngine.IsRound(x) && x.ThreadInfos != null && x.ThreadInfos.Count > 0) pre.Add(x); continue; }
                var t = o as ThreadFeature; if (t != null) foreach (Face x in t.ThreadedFace) pre.Add(x);
            }
            ie = app.CommandManager.CreateInteractionEvents(); ie.InteractionDisabled = false; ie.StatusBarText = "Pick holes or shafts to thread";
            se = ie.SelectEvents; se.Enabled = true; se.WindowSelectEnabled = true;
            se.AddSelectionFilter(SelectionFilterEnum.kPartFaceCylindricalFilter); se.AddSelectionFilter(SelectionFilterEnum.kPartFaceConicalFilter);
            se.OnSelect += OnPick; se.OnUnSelect += OnUnpick; ie.OnTerminate += OnTerminate;
            ie.Start();
            var r = new Rectangle(app.Left, app.Top, app.Width, app.Height); Location = new System.Drawing.Point(r.Left + 330, r.Top + 220);
            Show(new Owner(app));
            AddFaces(pre.Where(ThreadEngine.IsRound)); Refill();
        }

        void OnPick(ObjectsEnumerator just, SelectionDeviceEnum dev, Inventor.Point p, Point2d v, Inventor.View view) { Guard(Refill); }
        void OnUnpick(ObjectsEnumerator just, SelectionDeviceEnum dev, Inventor.Point p, Point2d v, Inventor.View view) { Guard(Refill); }
        void OnTerminate() { if (!closing) { closing = true; BeginInvoke(new Action(Close)); } }

        void AddFaces(IEnumerable<Face> faces)
        { foreach (var f in faces) { try { se.AddToSelectedEntities(f); } catch (COMException) { } } Refill(); }

        List<Face> Picked()
        {
            var r = new List<Face>();
            foreach (object o in se.SelectedEntities) { var x = o as FaceProxy; var f = x != null ? x.NativeObject : o as Face; if (f != null) r.Add(f); }
            return r;
        }

        string Len(double cm) { return doc.UnitsOfMeasure.GetStringFromValue(cm, UnitsTypeEnum.kDefaultDisplayLengthUnits); }

        void Refill()
        {
            targets = engine.Group(Picked()); list.BeginUpdate(); list.Items.Clear();
            foreach (var t in targets) list.Items.Add(new ListViewItem(new[] { t.Spec == null ? "(choose below)" : t.Label, t.Internal ? "Hole" : "Shaft", Len(2 * t.RadiusAt(t.Info == null ? t.Z0 : (t.Z0 + t.Z1) / 2)), Len(t.Z1 - t.Z0) }));
            list.EndUpdate();
            var old = plain; plain = targets.FirstOrDefault(t => t.Spec == null && !t.Conical);
            manual.Enabled = plain != null; shaft.Enabled = targets.Any(t => !t.Internal); ok.Enabled = targets.Count > 0;
            hint.Text = targets.Count == 0 ? "Pick tapped holes in the model, or any plain hole or shaft." : targets.Count + (targets.Count == 1 ? " thread selected." : " threads selected.") + (plain != null ? " Choose a thread for the faces that have none." : "");
            if (plain != null && (old == null || old.Internal != plain.Internal || Math.Abs(old.R0 - plain.R0) > 1e-5)) FillTypes();
        }

        // ------------------------------------------------------------ thread table

        static string[] Arr(object o) { var a = o as Array; return a == null ? new string[0] : a.Cast<object>().Select(x => Convert.ToString(x)).ToArray(); }

        static void Set(ComboBox c, string[] items, string want)
        { c.Items.Clear(); c.Items.AddRange(items); if (items.Length > 0) c.SelectedIndex = Math.Max(0, Array.IndexOf(items, want)); }

        void FillTypes()
        {
            string keep = type.Text; if (keep == "") keep = doc.UnitsOfMeasure.LengthUnits == UnitsTypeEnum.kInchLengthUnits || doc.UnitsOfMeasure.LengthUnits == UnitsTypeEnum.kFootLengthUnits ? "ANSI Unified Screw Threads" : "ISO Metric profile";
            filling = true;
            try
            {
                // Straight threads only: tapered ones need a tapered hole, which already carries its own thread.
                var ok = Arr(table.GetAvailableThreadTypes()).Where(t => { string u = t.ToUpperInvariant(); return !u.Contains("TAPER") && !u.Contains("NPT"); }).ToArray();
                Set(type, ok, keep);
            }
            finally { filling = false; }
            FillSizes();
        }

        static double Nominal(string s)
        { double d; var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"[0-9]*\.?[0-9]+"); return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }

        ThreadSpec SpecOf(string designation, string klass)
        { return ThreadSpec.FromInfo(table.CreateThreadInfo(plain.Internal, !left.Checked, type.Text, designation, klass)); }

        void FillSizes()
        {
            if (plain == null) return;
            string[] sizes; try { sizes = Arr(table.GetAvailableThreadSizes(plain.Internal, type.Text)); } catch (COMException) { sizes = new string[0]; }
            // Offer the size whose thread best fits the picked diameter: major for a shaft, minor for a hole.
            string best = null, bestD = null; double err = double.MaxValue;
            foreach (double u in new[] { 0.1, 2.54 }) foreach (var s in sizes.Where(x => { double n = Nominal(x) * u / 2; return n > plain.R0 * (plain.Internal ? 1.02 : 0.93) && n < plain.R0 * (plain.Internal ? 1.6 : 1.07); }).OrderBy(x => Math.Abs(Nominal(x) * u / 2 - plain.R0)).Take(4))
                {
                    try
                    {
                        string d = Arr(table.GetAvailableDesignations(plain.Internal, type.Text, s)).FirstOrDefault(); if (d == null) continue;
                        string k = Arr(table.GetAvailableClasses(plain.Internal, type.Text, d)).FirstOrDefault(); if (k == null) continue;
                        var sp = SpecOf(d, k); double e = Math.Abs((plain.Internal ? sp.MinorR : sp.MajorR) - plain.R0); if (e < err) { err = e; best = s; bestD = d; }
                    }
                    catch (Exception) { }
                }
            filling = true; try { Set(size, sizes, best); } finally { filling = false; }
            FillDesignations();
        }

        void FillDesignations()
        {
            if (plain == null) return;
            string[] a; try { a = Arr(table.GetAvailableDesignations(plain.Internal, type.Text, size.Text)); } catch (COMException) { a = new string[0]; }
            filling = true; try { Set(desig, a, null); } finally { filling = false; }
            FillClasses();
        }

        void FillClasses()
        {
            if (plain == null) return;
            string[] a; try { a = Arr(table.GetAvailableClasses(plain.Internal, type.Text, desig.Text)); } catch (COMException) { a = new string[0]; }
            string want = plain.Internal ? (a.Contains("6H") ? "6H" : "2B") : (a.Contains("6g") ? "6g" : "2A"); Set(cls, a, want);
        }

        // ------------------------------------------------------------ run

        double Value(System.Windows.Forms.TextBox b, string name)
        {
            string t = b.Text.Trim(); if (t == "") return 0;
            double v;
            try { v = Convert.ToDouble(doc.UnitsOfMeasure.GetValueFromExpression(t, UnitsTypeEnum.kDefaultDisplayLengthUnits)); }
            catch (COMException) { throw new ThreadException(name + ": \"" + t + "\" is not a valid length."); }
            if (v < 0) throw new ThreadException(name + " cannot be negative.");
            return v;
        }

        void Guard(Action a)
        { try { a(); } catch (Exception e) { hint.Text = e.Message; } }

        void Run()
        {
            ThreadOptions o; ThreadSpec manualSpec = null; var work = targets;
            try
            {
                o = new ThreadOptions { Length = Value(length, "Length"), Clearance = Value(clear, "Radial clearance"), Flip = flip.Checked, Chamfer = chamfer.Checked, Undercut = undercut.Checked, UndercutWidth = undercut.Checked ? Value(width, "Undercut width") : 0 };
                if (plain != null)
                {
                    if (desig.Text == "" || cls.Text == "") throw new ThreadException("Choose a thread size for the faces that have none.");
                    if (work.Any(t => t.Spec == null && t.Internal != plain.Internal)) throw new ThreadException("Thread plain holes and plain shafts separately.");
                    manualSpec = SpecOf(desig.Text, cls.Text);
                }
            }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text); return; }

            try { CutAll(work, manualSpec, o); }
            catch (Exception e) { MessageBox.Show(new Owner(app), "Something went wrong while cutting the threads:\n\n" + e, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { Close(); }
        }

        void CutAll(List<Target> work, ThreadSpec manualSpec, ThreadOptions o)
        {
            closing = true; StopPicking(); Enabled = false; System.Windows.Forms.Cursor.Current = Cursors.WaitCursor;
            var bad = new List<string>(); int done = 0; var tx = app.TransactionManager.StartTransaction((_Document)doc, "Model Threads");
            try
            {
                foreach (var t in work)
                {
                    app.StatusBarText = "Cutting thread " + (done + bad.Count + 1) + " of " + work.Count + "...";
                    try { engine.Cut(t, t.Spec ?? manualSpec, o); done++; } catch (Exception e) { bad.Add(e.Message); }
                }
                if (done > 0) tx.End(); else tx.Abort();
            }
            catch (Exception e) { try { tx.Abort(); } catch { } bad.Add(e.Message); done = 0; }
            app.StatusBarText = done + (done == 1 ? " thread modelled" : " threads modelled"); app.ActiveView.Update();
            if (bad.Count > 0) MessageBox.Show(new Owner(app), done + " of " + work.Count + " threads modelled.\n\n" + string.Join("\n\n", bad.Distinct().ToArray()), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void StopPicking()
        {
            if (ie == null) return;
            var i = ie; ie = null;
            try { se.OnSelect -= OnPick; se.OnUnSelect -= OnUnpick; i.OnTerminate -= OnTerminate; i.Stop(); } catch (COMException) { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { closing = true; StopPicking(); keys.Dispose(); base.OnFormClosed(e); }
    }

    /// <summary>Inventor owns the message loop, so Tab, Enter and Esc must be handed to a modeless WinForms dialog.</summary>
    sealed class KeyHook : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public int message; public IntPtr wParam, lParam; public int time, x, y; }
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, int thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        readonly Form form; readonly Proc proc; IntPtr hook;
        public KeyHook(Form f) { form = f; proc = Hook; hook = SetWindowsHookEx(3, proc, IntPtr.Zero, GetCurrentThreadId()); }
        IntPtr Hook(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && (w.ToInt64() & 1) != 0 && !form.IsDisposed && form.IsHandleCreated)
            {
                var m = (MSG)Marshal.PtrToStructure(l, typeof(MSG));
                if (m.message >= 0x100 && m.message <= 0x109 && (m.hwnd == form.Handle || IsChild(form.Handle, m.hwnd)))
                {
                    // Deliver the key here and blank the original so Inventor's shortcuts never see it.
                    var c = Control.FromChildHandle(m.hwnd); var msg = new Message { HWnd = m.hwnd, Msg = m.message, WParam = m.wParam, LParam = m.lParam };
                    var blank = m; blank.message = 0; Marshal.StructureToPtr(blank, l, false);
                    if (c == null || !c.PreProcessMessage(ref msg)) { TranslateMessage(ref m); DispatchMessage(ref m); }
                    return IntPtr.Zero;
                }
            }
            return CallNextHookEx(hook, code, w, l);
        }
        public void Dispose() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
    }
}
