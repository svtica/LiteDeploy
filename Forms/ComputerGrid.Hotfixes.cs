// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    ComputerGrid.Hotfixes.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: Hotfixes of the computers of the grid: item of the right-click and
//          Actions menus, and the one window (HotfixesForm).
// -----------------------------------------------------------------------------
using System.Windows.Forms;

namespace LiteDeploy
{
    public partial class ComputerGrid
    {
        readonly ToolStripMenuItem hotfixesItem = new ToolStripMenuItem();
        HotfixesForm hotfixesForm;

        /// <summary>A run is in progress in the window: closing LiteDeploy asks first.</summary>
        bool HotfixesRunning { get { return hotfixesForm != null && !hotfixesForm.IsDisposed && hotfixesForm.Running; } }

        void InitializeHotfixes()
        {
            hotfixesItem.Text = Localization.T("ComputerGrid.hotfixesItem.Text", "Hotfixes...");
            hotfixesItem.ToolTipText = Localization.T("ComputerGrid.hotfixesItem.ToolTipText", "Files and registry values to put on these computers (a test computer first, then by waves)");
            hotfixesItem.Click += (s, e) => ShowHotfixes();
            rowMenu.Items.Insert(rowMenu.Items.IndexOf(messageItem) + 1, hotfixesItem);
        }

        /// <summary>The Hotfixes window, with the checked computers (else the selected ones). One window: open already, it receives them.</summary>
        public void ShowHotfixes()
        {
            if (hotfixesForm == null || hotfixesForm.IsDisposed)
            {
                hotfixesForm = new HotfixesForm(ActionTargets());
                hotfixesForm.Show(FindForm());
                return;
            }
            hotfixesForm.AddComputers(ActionTargets());
            hotfixesForm.Activate();
        }
    }
}
