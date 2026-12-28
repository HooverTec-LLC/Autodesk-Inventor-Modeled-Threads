using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Inventor;

[assembly: AssemblyTitle("Modeled Threads")]
[assembly: AssemblyDescription("Cuts real helical threads in tapped holes and on shafts")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: ComVisible(false)]

namespace ModeledThreads
{
    [ComVisible(true), Guid("6D0B5C1E-3A0F-4B57-9C39-7B1C8F2E4A61"), ProgId("ModeledThreads.AddIn"), ClassInterface(ClassInterfaceType.None)]
    public class AddIn : ApplicationAddInServer
    {
        const string Cid = "{6D0B5C1E-3A0F-4B57-9C39-7B1C8F2E4A61}";
        Inventor.Application app; ButtonDefinition cut, update; UserInterfaceEvents ui; ThreadForm form;

        public void Activate(ApplicationAddInSite site, bool firstTime)
        {
            app = site.Application;
            var d = app.CommandManager.ControlDefinitions;
            cut = d.AddButtonDefinition("Model\nThreads", "ModeledThreads.Cut", CommandTypesEnum.kShapeEditCmdType, Cid,
                "Cuts real threads in tapped holes, or in any plain hole or shaft you pick", "Model Threads", Icon(16, false), Icon(32, false), ButtonDisplayEnum.kDisplayTextInLearningMode);
            update = d.AddButtonDefinition("Update\nThreads", "ModeledThreads.Update", CommandTypesEnum.kShapeEditCmdType, Cid,
                "Resizes modelled threads after their holes have changed size or depth", "Update Threads", Icon(16, true), Icon(32, true), ButtonDisplayEnum.kDisplayTextInLearningMode);
            cut.OnExecute += OnCut; update.OnExecute += OnUpdate;
            ui = app.UserInterfaceManager.UserInterfaceEvents; ui.OnResetRibbonInterface += OnReset;
            AddRibbon();
        }

        void AddRibbon()
        {
            var tab = app.UserInterfaceManager.Ribbons["Part"].RibbonTabs["id_TabModel"];
            foreach (RibbonPanel p in tab.RibbonPanels) if (p.InternalName == "ModeledThreads.Panel") return;
            var panel = tab.RibbonPanels.Add("Modeled Threads", "ModeledThreads.Panel", Cid, "", false);
            panel.CommandControls.AddButton(cut, true, true, "", false);
            panel.CommandControls.AddButton(update, true, true, "", false);
        }
        void OnReset(NameValueMap context) { AddRibbon(); }

        PartDocument Part()
        {
            var d = app.ActiveEditDocument as PartDocument;
            if (d == null) MessageBox.Show(new Owner(app), "Open a part, or edit one in place, first.", "Model Threads");
            return d;
        }

        void OnCut(NameValueMap context)
        {
            try
            {
                if (form != null && !form.IsDisposed) { form.Activate(); return; }
                var d = Part(); if (d == null) return;
                form = new ThreadForm(app, d); form.FormClosed += (s, e) => form = null; form.Begin();
            }
            catch (Exception e) { Fail(e); }
        }

        void OnUpdate(NameValueMap context)
        {
            var d = Part(); if (d == null) return;
            var tx = app.TransactionManager.StartTransaction((_Document)d, "Update Threads");
            try
            {
                var en = new ThreadEngine(app, d); var bad = new List<string>();
                if (en.Modeled().Count == 0) { tx.Abort(); tx = null; MessageBox.Show(new Owner(app), "This part has no threads made by Model Threads.", "Update Threads"); return; }
                int n = en.UpdateAll(bad); tx.End(); tx = null;
                if (bad.Count > 0) MessageBox.Show(new Owner(app), n + " updated. These need attention:\n\n" + string.Join("\n", bad.ToArray()), "Update Threads", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else app.StatusBarText = n + (n == 1 ? " thread updated" : " threads updated");
            }
            catch (Exception e) { if (tx != null) tx.Abort(); Fail(e); }
        }

        void Fail(Exception e) { MessageBox.Show(new Owner(app), e.Message, "Model Threads", MessageBoxButtons.OK, MessageBoxIcon.Error); }

        public void Deactivate()
        {
            if (form != null) form.Close();
            cut.OnExecute -= OnCut; update.OnExecute -= OnUpdate; ui.OnResetRibbonInterface -= OnReset;
            cut = update = null; ui = null; app = null; GC.Collect(); GC.WaitForPendingFinalizers();
        }
        public void ExecuteCommand(int id) { }
        public object Automation { get { return null; } }

        // ---- icons are drawn in code so the add-in is a single file
        class Pic : AxHost { Pic() : base("") { } public static object Of(Image i) { return GetIPictureDispFromPicture(i); } }

        static object Icon(int n, bool refresh)
        {
            var b = new Bitmap(n, n); float k = n / 32f;
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(k, k);
                using (var body = new SolidBrush(System.Drawing.Color.FromArgb(150, 160, 172))) using (var hole = new SolidBrush(System.Drawing.Color.FromArgb(70, 80, 94)))
                using (var line = new Pen(System.Drawing.Color.FromArgb(255, 170, 60), 2.6f))
                {
                    g.FillRectangle(body, 2, 3, 28, 26); g.FillRectangle(hole, 9, 3, 14, 26);
                    for (int i = 0; i < 4; i++) g.DrawLine(line, 8, 10 + i * 6, 24, 6 + i * 6);
                }
                if (refresh) using (var bg = new SolidBrush(System.Drawing.Color.FromArgb(40, 120, 200))) using (var w = new Pen(System.Drawing.Color.White, 2.4f))
                { g.FillEllipse(bg, 15, 15, 17, 17); g.DrawArc(w, 19, 19, 9, 9, 20, 290); g.DrawLine(w, 28, 17, 28, 22); }
            }
            return Pic.Of(b);
        }
    }

    class Owner : IWin32Window
    {
        readonly IntPtr h; public Owner(Inventor.Application a) { h = new IntPtr(a.MainFrameHWND); }
        public IntPtr Handle { get { return h; } }
    }
}
