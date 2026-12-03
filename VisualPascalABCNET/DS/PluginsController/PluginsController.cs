// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.IO;
using PascalABCCompiler;
using System.Linq;
using System.Windows.Forms;

namespace VisualPascalABCPlugins
{
    public class PluginLoadingError : Exception
    {
        public Exception Error;
        public string FileName;
        public PluginLoadingError(string FileName, Exception e)
            :base(FileName)
        {
            Error = e;
            this.FileName = FileName;
        }
        public override string ToString()
        {
            return string.Format(PascalABCCompiler.StringResources.Get("VPPC_PLUGIN_{0}_LOADING_ERROR_{1}"), Path.GetFileName(FileName),Error);
        }
    }
    public class PluginsController
    {
        private IWorkbench workbench;
        private List<IVisualPascalABCPlugin> plugins = new List<IVisualPascalABCPlugin>();
        public List<IVisualPascalABCPlugin> Plugins
        {
            get { return plugins; }
        }
        private List<PluginLoadingError> errorList = new List<PluginLoadingError>();
        public List<PluginLoadingError> ErrorList
        {
            get { return errorList; }
        }
        public System.Windows.Forms.ToolStripMenuItem ToolStripMenuItem = null;
        public System.Windows.Forms.ToolStrip ToolStrip = null;
        public IVisualEnvironmentCompiler VisualEnvironmentCompiler = null;
        public PluginsController(IVisualEnvironmentCompiler VisualEnvironmentCompiler)
        {
            this.VisualEnvironmentCompiler = VisualEnvironmentCompiler;
        }
        public PluginsController(IVisualEnvironmentCompiler VisualEnvironmentCompiler,System.Windows.Forms.ToolStripMenuItem ToolStripMenuItem, System.Windows.Forms.ToolStrip ToolStrip, IWorkbench workbench)
        {
            this.ToolStripMenuItem = ToolStripMenuItem;
            this.ToolStrip = ToolStrip;
            this.VisualEnvironmentCompiler = VisualEnvironmentCompiler;
            this.workbench = workbench;
        }

        private const int CodeTemplatesOrder = 0;
        private const int PT4Order = 1;
        private readonly List<(int Order, List<ToolStripMenuItem> Items)> menuGroups =
            new List<(int Order, List<ToolStripMenuItem> Items)>();
        private readonly List<(int Order, List<ToolStripButton> Items)> toolbarGroups =
            new List<(int Order, List<ToolStripButton> Items)>();
        delegate void AddInGuiDelegate(IVisualPascalABCPlugin Plugin);
        private void AddInGUI(IVisualPascalABCPlugin Plugin)
        {
            // Apply plugin buttons and AfterAddInGUI changes in one layout pass.
            var form = workbench?.MainForm;
            var panel = ToolStrip?.Parent;
            form?.SuspendLayout();
            panel?.SuspendLayout();
            ToolStrip?.SuspendLayout();
            try { AddInGUICore(Plugin); }
            finally
            {
                ToolStrip?.ResumeLayout(true);
                panel?.ResumeLayout(true);
                form?.ResumeLayout(true);
            }
        }

        private void AddInGUICore(IVisualPascalABCPlugin Plugin)
        {
            if (ToolStripMenuItem == null) return;
            List<IPluginGUIItem> MenuItems=new List<IPluginGUIItem>(),ToolBarItems=new List<IPluginGUIItem>();
            Plugin.GetGUI(MenuItems, ToolBarItems);
            int order = GetPluginOrder(Plugin);
            if (MenuItems.Count > 0)
            {
                int nextGroup = menuGroups.FindIndex(group => group.Order > order);
                var items = new List<ToolStripMenuItem>();
                foreach (IPluginGUIItem Item in MenuItems)
                {
                    System.Windows.Forms.ToolStripMenuItem menuItem = new System.Windows.Forms.ToolStripMenuItem();
                    menuItem.Image = Item.Image;
                    menuItem.ImageTransparentColor = Item.ImageTransparentColor;
                    menuItem.Text = Item.Text;
                    //menuItem.ToolTipText = Item.Hint; 
                    menuItem.Tag = Item;
                    Item.menuItem = menuItem;
                    menuItem.ShortcutKeys = Item.ShortcutKeys;
                    if (Item.ShortcutKeyDisplayString != null)
                        menuItem.ShortcutKeyDisplayString = Item.ShortcutKeyDisplayString;
                    menuItem.Click += new EventHandler(item_Click);
                    if (nextGroup < 0)
                        ToolStripMenuItem.DropDownItems.Add(menuItem);
                    else
                        ToolStripMenuItem.DropDownItems.Insert(ToolStripMenuItem.DropDownItems.IndexOf(menuGroups[nextGroup].Items[0]), menuItem);
                    items.Add(menuItem);
                    PascalABCCompiler.StringResources.SetTextForObject(menuItem, "");
                }
                menuGroups.Insert(nextGroup < 0 ? menuGroups.Count : nextGroup, (order, items));
            }
            if (ToolBarItems.Count > 0)
            {
                int nextGroup = toolbarGroups.FindIndex(group => group.Order > order);
                var buttons = new List<ToolStripButton>();
                foreach (IPluginGUIItem Item in ToolBarItems)
                {
                    System.Windows.Forms.ToolStripButton button = null;
                    button = new System.Windows.Forms.ToolStripButton();
                    button.Image = Item.Image;
                    button.ImageTransparentColor = Item.ImageTransparentColor;
                    //button.Text = Item.Text;
                    button.ToolTipText = Item.Hint;
                    button.Click += new EventHandler(button_Click);
                    button.Tag = Item;
                    Item.toolStripButton = button;
                    if (nextGroup < 0)
                        ToolStrip.Items.Add(button);
                    else
                        ToolStrip.Items.Insert(ToolStrip.Items.IndexOf(toolbarGroups[nextGroup].Items[0]), button);
                    buttons.Add(button);
                    PascalABCCompiler.StringResources.SetTextForObject(button, "");
                }
                toolbarGroups.Insert(nextGroup < 0 ? toolbarGroups.Count : nextGroup, (order, buttons));
            }
            //ToolStrip.Refresh();
            if (ToolStripMenuItem.Visible == false) 
                ToolStripMenuItem.Visible = true;
            if (Plugin is IExtendedVisualPascalABCPlugin iex)
                iex.AfterAddInGUI();
        }

        private static int GetPluginOrder(IVisualPascalABCPlugin plugin)
        {
            switch (plugin.GetType().Name)
            {
                case "CodeTemplates_VisualPascalABCPlugin": return CodeTemplatesOrder;
                case "PT4Provider_VisualPascalABCPlugin": return PT4Order;
                case "CompilerController_VisualPascalABCPlugin": return 2;
                default: return 3;
            }
        }

        private void AddPluginSeparators()
        {
            if (ToolStripMenuItem != null)
                AddPluginSeparators(ToolStripMenuItem.DropDownItems, menuGroups, false);
            if (ToolStrip != null)
                AddPluginSeparators(ToolStrip.Items, toolbarGroups, true);
        }

        private static void AddPluginSeparators<T>(ToolStripItemCollection items,
            List<(int Order, List<T> Items)> groups, bool toolbar) where T : ToolStripItem
        {
            int previousOrder = -1;
            int previousCount = 0;
            foreach (var group in groups)
            {
                var available = group.Items.Where(item => item.Available).ToList();
                if (available.Count == 0)
                    continue;
                bool sameToolbarGroup = toolbar && previousOrder == CodeTemplatesOrder && group.Order == PT4Order;
                bool followsCodeOrPT4 = previousOrder == CodeTemplatesOrder || (toolbar && previousOrder == PT4Order);
                if (!sameToolbarGroup && previousCount != 0 && (followsCodeOrPT4 || previousCount > 1 || available.Count > 1))
                {
                    int index = items.IndexOf(available[0]);
                    int previous = index - 1;
                    while (previous >= 0 && !items[previous].Available)
                        previous--;
                    if (previous >= 0 && !(items[previous] is ToolStripSeparator))
                        items.Insert(index, new ToolStripSeparator());
                }
                previousOrder = group.Order;
                previousCount = available.Count;
            }
        }
        void button_Click(object sender, EventArgs e)
        {
            ((IPluginGUIItem)((System.Windows.Forms.ToolStripButton)sender).Tag).Execute();
        }

        void item_Click(object sender, EventArgs e)
        {
            ((IPluginGUIItem)((System.Windows.Forms.ToolStripItem)sender).Tag).Execute();
        }
        public void AddPlugins()
        {
            AddPlugins(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().ManifestModule.FullyQualifiedName));
        }
        public void AddPlugins(string DirectoryName)
        {
            DirectoryInfo di = new DirectoryInfo(DirectoryName);
            FileInfo[] dllfiles = di.GetFiles("*.dll");
            System.Reflection.Assembly assembly = null;
            VisualPascalABCPlugins.IVisualPascalABCPlugin Plugin;
            foreach (FileInfo fi in dllfiles)
            {
                if (StringConstants.platformLibraries.Contains(fi.Name.ToLower()))
                    continue;

                if (fi.Name.StartsWith("NETXP.", StringComparison.InvariantCultureIgnoreCase) || fi.Name.StartsWith("Mono.", StringComparison.InvariantCultureIgnoreCase) || fi.Name.StartsWith("ICSharpCode.", StringComparison.InvariantCultureIgnoreCase))
                    continue;
                try
                {
                    assembly = System.Reflection.Assembly.LoadFile(fi.FullName);
                    try
                    {
                        Type[] types = assembly.GetTypes();

                        foreach (Type type in types)
                        {
                            if (type.Name.IndexOf("VisualPascalABCPlugin") >= 0 && type.IsClass)
                            {
                                Object obj = Activator.CreateInstance(type, workbench);
                                if (obj is VisualPascalABCPlugins.IVisualPascalABCPlugin)
                                {
                                    Plugin = obj as VisualPascalABCPlugins.IVisualPascalABCPlugin;
                                    Plugins.Add(Plugin);
                                    VisualEnvironmentCompiler.BeginInvoke(new AddInGuiDelegate(AddInGUI), Plugin);
                                }
                            }
                        }

                    }
                    catch (Exception e)
                    {
                        ErrorList.Add(new PluginLoadingError(fi.FullName, e));
                    }

                }
                catch (Exception e)
                {
                    //если dll не нетовская
                }
            }
            VisualEnvironmentCompiler.BeginInvoke(new Action(AddPluginSeparators));
        }
    }
}
