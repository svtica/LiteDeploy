// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixesForm.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Tools > Hotfixes: the hotfixes of the team and, for the one chosen,
//          the computers with their last known state. Check, Apply and Undo run
//          on the checked computers, a few at a time, in the background: a test
//          computer first, then the others by waves.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiteDeploy
{
    public class HotfixesForm : Form
    {
        const int Parallel = 4;

        readonly ListView hotfixList = new ListView();
        readonly TextBox detailsBox = new TextBox();
        readonly ListView computerList = new ListView();
        readonly Label statusLabel = new Label();
        readonly Button newButton = new Button(), folderButton = new Button(), refreshButton = new Button();
        readonly Button allButton = new Button(), noneButton = new Button(), remainingButton = new Button();
        readonly Button checkButton = new Button(), applyButton = new Button(), undoButton = new Button(), stopButton = new Button(), closeButton = new Button();
        readonly HotfixStateStore store;
        readonly String root;
        readonly List<String> targets = new List<String>();
        Hotfix current;
        int running;
        volatile bool stop;

        public HotfixesForm(IEnumerable<String> computers) : this(computers, UserSettings.Current.HotfixesFolder, HotfixStateStore.DefaultPath) { }

        internal HotfixesForm(IEnumerable<String> computers, String root, String statePath)
        {
            this.root = root;
            store = new HotfixStateStore(statePath);
            targets.AddRange(computers);
            Text = Localization.T("HotfixesForm.Text", "Hotfixes");
            ClientSize = new Size(860, 560);
            MinimumSize = new Size(760, 460);
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false;

            Prepare(hotfixList, 12, 12, 836, 120, AnchorStyles.Top);
            hotfixList.MultiSelect = false;
            hotfixList.Columns.Add(Localization.T("HotfixesForm.Hotfix", "Hotfix"), 220);
            hotfixList.Columns.Add(Localization.T("HotfixesForm.Title", "Title"), 590);
            hotfixList.SelectedIndexChanged += (s, e) => ShowHotfix();

            detailsBox.Multiline = true;
            detailsBox.ReadOnly = true;
            detailsBox.ScrollBars = ScrollBars.Vertical;
            detailsBox.SetBounds(12, 170, 836, 92);
            detailsBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Prepare(computerList, 12, 270, 836, 176, AnchorStyles.Top | AnchorStyles.Bottom);
            computerList.CheckBoxes = true;
            computerList.ShowItemToolTips = true;
            computerList.Columns.Add(Localization.T("TeamViewerIdForm.Computer", "Computer"), 150);
            computerList.Columns.Add(Localization.T("HotfixesForm.State", "State"), 200);
            computerList.Columns.Add(Localization.T("HotfixesForm.Date", "Date"), 120);
            computerList.Columns.Add(Localization.T("HotfixesForm.Message", "Last result"), 340);
            computerList.ItemChecked += (s, e) => UpdateButtons();

            AnchorStyles top = AnchorStyles.Top | AnchorStyles.Left, bottom = AnchorStyles.Bottom | AnchorStyles.Left;
            Prepare(newButton, Localization.T("HotfixesForm.New", "New hotfix..."), 12, 138, 130, top, NewHotfix);
            Prepare(folderButton, Localization.T("HotfixesForm.Folder", "Open the folder"), 148, 138, 130, top, OpenFolder);
            Prepare(refreshButton, Localization.T("HotfixesForm.Refresh", "Refresh"), 284, 138, 100, top, () => LoadHotfixes(current == null ? null : current.Id));
            Prepare(allButton, Localization.T("HotfixesForm.All", "Check all"), 12, 452, 110, bottom, () => CheckRows(i => true));
            Prepare(noneButton, Localization.T("HotfixesForm.None", "Uncheck all"), 128, 452, 110, bottom, () => CheckRows(i => false));
            Prepare(remainingButton, Localization.T("HotfixesForm.Remaining", "Check those not applied"), 244, 452, 190, bottom,
                () => CheckRows(i => i.Tag == null || (String)i.Tag == HotfixPolicy.StateNotApplied));
            Prepare(checkButton, Localization.T("HotfixesForm.Check", "Read the state"), 12, 520, 140, bottom, () => Start(HotfixPolicy.Check));
            Prepare(applyButton, Localization.T("HotfixesForm.Apply", "Apply..."), 158, 520, 100, bottom, () => Start(HotfixPolicy.Apply));
            Prepare(undoButton, Localization.T("HotfixesForm.Undo", "Undo..."), 264, 520, 100, bottom, () => Start(HotfixPolicy.Undo));
            Prepare(stopButton, Localization.T("HotfixesForm.Stop", "Stop"), 370, 520, 100, bottom, () => { stop = true; UpdateButtons(); });
            Prepare(closeButton, Localization.T("CredentialsForm.Close", "Close"), 773, 520, 75, AnchorStyles.Bottom | AnchorStyles.Right, Close);
            CancelButton = closeButton;

            statusLabel.SetBounds(12, 488, 836, 18);
            statusLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            statusLabel.AutoEllipsis = true;

            Controls.AddRange(new Control[] { hotfixList, newButton, folderButton, refreshButton, detailsBox, computerList, allButton, noneButton, remainingButton,
                statusLabel, checkButton, applyButton, undoButton, stopButton, closeButton });
            Theme.Apply(this);
            UpdateButtons();
            Shown += (s, e) => LoadHotfixes(null);
            FormClosing += HotfixesForm_FormClosing;
        }

        internal bool Running { get { return running > 0; } }

        static void Prepare(ListView list, int x, int y, int width, int height, AnchorStyles vertical)
        {
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.SetBounds(x, y, width, height);
            list.Anchor = vertical | AnchorStyles.Left | AnchorStyles.Right;
        }

        static void Prepare(Button button, String text, int x, int y, int width, AnchorStyles anchor, Action click)
        {
            button.Text = text;
            button.SetBounds(x, y, width, 25);
            button.Anchor = anchor;
            button.Click += (s, e) => click();
        }

        /// <summary>The window is already open: the computers now checked or selected in the grid are added, and checked.</summary>
        public void AddComputers(IEnumerable<String> computers)
        {
            foreach (String c in computers.Where(c => !targets.Contains(c, ComputerName.Comparer))) targets.Add(c);
            if (running == 0) ShowComputers();
        }

        // ---- Hotfixes -----------------------------------------------------------------

        // The folder is on the network: read in the background
        void LoadHotfixes(String select)
        {
            if (String.IsNullOrWhiteSpace(root))
            {
                statusLabel.Text = Localization.T("HotfixesForm.NoRoot", "Set the shared folder of the team in App > Options: the hotfixes are in its LiteDeploy\\hotfixes folder.");
                return;
            }
            statusLabel.Text = Localization.T("HotfixesForm.Loading", "Reading the hotfixes...");
            InBackground(() =>
            {
                List<Hotfix> found = null;
                String error = null;
                try { found = HotfixLibrary.List(root); }
                catch (Exception ex) { error = ex.Message; }
                OnWindow(() =>
                {
                    if (running > 0) return;
                    statusLabel.Text = error ?? (found.Count == 0 ? Localization.F("HotfixesForm.Empty", "No hotfix in {0}.", root) : "");
                    if (error == null) ShowHotfixes(found, select);
                });
            });
        }

        void ShowHotfixes(List<Hotfix> found, String select)
        {
            hotfixList.BeginUpdate();
            hotfixList.Items.Clear();
            foreach (Hotfix h in found)
                hotfixList.Items.Add(new ListViewItem(new[] { h.Id, h.Manifest != null ? h.Manifest.Title : Localization.F("HotfixesForm.Refused", "Refused: {0}", h.Error) }) { Name = h.Id, Tag = h });
            hotfixList.EndUpdate();
            ListViewItem item = (select == null ? null : hotfixList.Items[select]) ?? (found.Count > 0 ? hotfixList.Items[0] : null);
            if (item != null) { item.Selected = true; item.EnsureVisible(); }
            ShowHotfix();
        }

        void ShowHotfix()
        {
            Hotfix h = hotfixList.SelectedItems.Count == 0 ? null : (Hotfix)hotfixList.SelectedItems[0].Tag;
            current = h;
            if (h == null) detailsBox.Text = "";
            else if (h.Manifest == null) detailsBox.Text = h.Error;
            else
            {
                List<String> lines = HotfixLibrary.Describe(h.Manifest);
                if (h.Manifest.Description.Length > 0) lines.Insert(0, h.Manifest.Description.Replace("\r", "").Replace("\n", Environment.NewLine));
                detailsBox.Text = String.Join(Environment.NewLine, lines);
            }
            ShowComputers();
        }

        void NewHotfix()
        {
            using (NewHotfixForm f = new NewHotfixForm(root))
                if (f.ShowDialog(this) == DialogResult.OK) LoadHotfixes(f.CreatedId);
        }

        void OpenFolder()
        {
            String folder = current != null ? current.Folder : root;
            try
            {
                if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(Localization.F("HotfixesForm.Empty", "No hotfix in {0}.", root));
                Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ---- Computers ----------------------------------------------------------------

        // The computers of the grid (checked), then the ones with a known state for this hotfix
        void ShowComputers()
        {
            List<HotfixState> states = new List<HotfixState>();
            try { if (current != null) states = store.Of(current.Id); }
            catch (Exception ex) { statusLabel.Text = ex.Message; }
            computerList.BeginUpdate();
            computerList.Items.Clear();
            foreach (String c in targets.Concat(states.Select(s => s.Computer)).Distinct(ComputerName.Comparer))
            {
                ListViewItem item = new ListViewItem(new[] { c, "", "", "" }) { Name = c, Checked = targets.Contains(c, ComputerName.Comparer) };
                ShowState(item, states.FirstOrDefault(s => ComputerName.Comparer.Equals(s.Computer, c)));
                computerList.Items.Add(item);
            }
            computerList.EndUpdate();
            UpdateButtons();
        }

        void ShowState(ListViewItem item, HotfixState s)
        {
            item.Tag = s == null ? null : s.State;
            item.SubItems[1].Text = s == null ? "" : StateText(s.State);
            // A manifest changed since: the state is the one of the earlier version
            if (s != null && s.State != null && current != null && !HotfixPolicy.Same(s.Manifest, current.Sha256))
                item.SubItems[1].Text += " " + Localization.T("HotfixesForm.EarlierVersion", "(earlier version)");
            item.SubItems[2].Text = s == null ? "" : s.Date.ToString("g");
            item.SubItems[3].Text = s == null ? "" : s.Message;
            item.ToolTipText = s == null ? "" : String.IsNullOrEmpty(s.Details) ? s.Message : s.Message + Environment.NewLine + s.Details;
        }

        static String StateText(String state)
        {
            switch (state)
            {
                case HotfixPolicy.StateApplied: return Localization.T("HotfixesForm.StateApplied", "Applied");
                case HotfixPolicy.StateNotApplied: return Localization.T("HotfixesForm.StateNotApplied", "Not applied");
                case HotfixPolicy.StateNotApplicable: return Localization.T("HotfixesForm.StateNotApplicable", "Not applicable");
                case HotfixPolicy.StatePendingRestart: return Localization.T("HotfixesForm.StatePending", "Restart needed");
                case HotfixPolicy.StateChanged: return Localization.T("HotfixesForm.StateChanged", "Changed since");
                case HotfixPolicy.StateError: return Localization.T("HotfixesForm.StateError", "Error");
                default: return "";
            }
        }

        void CheckRows(Func<ListViewItem, bool> want)
        {
            foreach (ListViewItem i in computerList.Items) i.Checked = want(i);
        }

        void UpdateButtons()
        {
            bool idle = running == 0;
            int count = computerList.CheckedItems.Count;
            hotfixList.Enabled = computerList.Enabled = refreshButton.Enabled = allButton.Enabled = noneButton.Enabled = remainingButton.Enabled = idle;
            newButton.Enabled = folderButton.Enabled = idle && !String.IsNullOrWhiteSpace(root);
            checkButton.Enabled = applyButton.Enabled = undoButton.Enabled = idle && count > 0 && current != null && current.Manifest != null;
            stopButton.Enabled = !idle && !stop;
            if (idle && count > 0 && current != null && current.Manifest != null) statusLabel.Text = Localization.F("HotfixesForm.Checked", "{0} checked computer(s)", count);
        }

        // ---- Runs ---------------------------------------------------------------------

        bool Confirm(Hotfix h, String action, int count)
        {
            if (action == HotfixPolicy.Check) return true;
            if (action == HotfixPolicy.Undo)
                return MessageBox.Show(this, Localization.F("HotfixesForm.ConfirmUndo", "Put back what the hotfix {0} replaced on {1} computer(s)?\n\nIts services are stopped, then restarted. The computers are not restarted.", h.Id, count),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            List<String> lines = HotfixLibrary.Describe(h.Manifest);
            String what = String.Join("\n", lines.Take(12)) + (lines.Count > 12 ? "\n" + Localization.F("HotfixesForm.More", "... and {0} more", lines.Count - 12) : "");
            if (MessageBox.Show(this, Localization.F("HotfixesForm.ConfirmApply", "Apply the hotfix {0} to {1} computer(s)?\n\n{2}\n\nWhat is replaced is saved on each computer (Undo). The computers are not restarted.", h.Id, count, what),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            bool tested = HotfixStateStore.IsTested(store.Of(h.Id), h.Sha256);
            return !HotfixStateStore.NeedsTestFirst(count, tested)
                || MessageBox.Show(this, Localization.F("HotfixesForm.ConfirmWave", "This hotfix is not applied on any computer yet. Apply it to one test computer first, check the product there, then go on by waves.\n\nApply it to {0} computers at once anyway?", count),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Stop, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void Start(String action)
        {
            Hotfix h = current;
            List<String> names = computerList.CheckedItems.Cast<ListViewItem>().Select(i => i.Name).ToList();
            if (running > 0 || h == null || h.Manifest == null || names.Count == 0) return;
            String missing = RemoteRunner.Prerequisite();
            if (missing != null) { MessageBox.Show(this, missing, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            try { if (!Confirm(h, action, names.Count)) return; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

            stop = false;
            int next = -1, done = 0, failed = 0, threads = Math.Min(Parallel, names.Count);
            running = threads;
            foreach (String name in names) computerList.Items[name].SubItems[3].Text = Localization.T("HotfixesForm.Waiting", "Waiting...");
            statusLabel.Text = Localization.F("HotfixesForm.Progress", "{0} of {1} computer(s) done, {2} failed", 0, names.Count, 0);
            UpdateButtons();
            for (int t = 0; t < threads; t++)
                InBackground(() =>
                {
                    int i;
                    while (!stop && (i = Interlocked.Increment(ref next)) < names.Count)
                    {
                        String name = names[i];
                        OnWindow(() => computerList.Items[name].SubItems[3].Text = Localization.T("HotfixesForm.Running", "In progress..."));
                        HotfixState result = HotfixLibrary.Run(name, h, action);
                        // Saved here: the result is kept even when the window was closed
                        try { store.Set(result); }
                        catch (Exception ex) { result.Message += " (hotfixes.xml: " + ex.Message + ")"; }
                        OnWindow(() =>
                        {
                            done++;
                            if (!result.Ok) failed++;
                            ShowState(computerList.Items[name], result);
                            statusLabel.Text = Localization.F("HotfixesForm.Progress", "{0} of {1} computer(s) done, {2} failed", done, names.Count, failed);
                        });
                    }
                    OnWindow(() =>
                    {
                        if (--running > 0) return;
                        String summary = statusLabel.Text;
                        // Stopped: the computers not started show their known state again
                        if (done < names.Count) ShowComputers();
                        UpdateButtons();
                        statusLabel.Text = summary;
                    });
                });
        }

        static void InBackground(Action work)
        {
            new Thread(() => work()) { IsBackground = true }.Start();
        }

        void OnWindow(Action action)
        {
            if (IsDisposed) return;
            try { BeginInvoke(new MethodInvoker(action)); }
            catch (InvalidOperationException) { }
        }

        void HotfixesForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (running == 0 || e.CloseReason != CloseReason.UserClosing) return;
            if (MessageBox.Show(this, Localization.T("HotfixesForm.ConfirmClose", "A run is in progress. Close the window? The computers in progress finish; the others are not started."),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) stop = true;
            else e.Cancel = true;
        }
    }
}
