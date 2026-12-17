
using SpacerUnion.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SpacerUnion
{
   

    public partial class ObjTree : Form
    {

        public static TreeNode previousSelectedNode = null;
        public static QuickVobsManager quickVobMan = null;


        public static Dictionary<uint, TreeEntry> globalEntries = new Dictionary<uint, TreeEntry>();
        public static Dictionary<uint, TreeEntry> matEntries = new Dictionary<uint, TreeEntry>();
        public static Dictionary<uint, TreeEntry> tempEntries = new Dictionary<uint, TreeEntry>();
        private static Dictionary<string, TreeNode> _folderCache = new Dictionary<string, TreeNode>();


        static bool nextAfterEventBlocked = false;
        static TreeNode lastSelectedNode = null;
        static bool IsWaypointReload = false;
        private TreeNode dragHoverNode;
        private Color dragHoverBackColor;
        private Color dragHoverForeColor;
        private Point? dragInsertionLineStart;
        private Point? dragInsertionLineEnd;
        private uint contextMenuParentVob;
        private readonly ToolTip groupSelectionTip;

        public ObjTree()
        {
            InitializeComponent();
            ((GroupSelectionTreeView)globalTree).GroupClick =
                (point, modifiers, twice) => HandleGroupTreeClick(globalTree, point, modifiers, twice);
            ((GroupSelectionTreeView)quickTree).GroupClick =
                (point, modifiers, twice) => HandleGroupTreeClick(quickTree, point, modifiers, twice);
            groupSelectionTip = new ToolTip(components);
            UpdateGroupSelectionTip();
            Helper.EnableDoubleBuffering(globalTree);
            ApplyPolySelectionActiveStyle();
            Theme.ThemeChanged += ApplyPolySelectionActiveStyle;
            globalTree.AllowDrop = true;
            globalTree.ItemDrag += globalTree_ItemDrag;
            globalTree.DragEnter += globalTree_DragEnter;
            globalTree.DragOver += globalTree_DragOver;
            globalTree.DragDrop += globalTree_DragDrop;
            globalTree.DragLeave += globalTree_DragLeave;
            quickVobMan = new QuickVobsManager();

            //this.imageListObjects.ImageSize = new Size(16, 16);
        }

        private void ApplyPolySelectionActiveStyle()
        {
            labelPolySelectionActive.BackColor = Theme.BgPanel;
            labelPolySelectionActive.ForeColor = Theme.Error;
            globalTree.Invalidate();
            quickTree.Invalidate();
        }

        private void UpdateGroupSelectionTip()
        {
            groupSelectionTip.SetToolTip(globalTree, Localizator.Get("MULTI_LIST_HELP"));
            groupSelectionTip.SetToolTip(quickTree, Localizator.Get("MULTI_LIST_HELP"));
        }

        /// <summary>Consume a group click before native tree selection; false preserves normal navigation.</summary>
        internal bool HandleGroupTreeClick(TreeView tree, Point point, Keys modifiers, bool twice)
        {
            if (SpacerNET.form == null || !SpacerNET.form.IsMultiSelectionMode
                || string.IsNullOrEmpty(SpacerNET.form.currentWorldName)) return false;
            var hit = tree.HitTest(point);
            // Expanders and folders keep their normal tree navigation behavior.
            uint vob;
            if ((hit.Location & (TreeViewHitTestLocations.Label | TreeViewHitTestLocations.Image)) == 0
                || !TryGetVobNode(hit.Node, out vob)) return false;
            if (Imports.Extern_IsGameModActive() != 0) return true;
            int action = (modifiers & Keys.Alt) != 0 ? 2
                : (modifiers & (Keys.Control | Keys.Shift)) != 0 ? 1 : 0;
            int count = Imports.Extern_ChangeMultiSelection(vob, action);
            if (count >= 0)
            {
                tree.SelectedNode = hit.Node;
                if (twice && action == 0) Imports.Extern_SelectVob(vob);
            }
            SpacerNET.form.RefreshMultiSelectionWindow();
            return true;
        }

        /// <summary>Share one backend address snapshot between Objects and Fast access highlighting.</summary>
        internal void RefreshMultiSelection(bool active)
        {
            if (IsDisposed) return;
            var selected = new HashSet<uint>();
            if (active)
            {
                int count = Imports.Extern_GetMultiSelectionVobs(null, 0);
                if (count > 0)
                {
                    var addresses = new uint[count];
                    count = Imports.Extern_GetMultiSelectionVobs(addresses, addresses.Length);
                    selected.UnionWith(addresses.Take(Math.Max(0, Math.Min(count, addresses.Length))));
                }
            }
            ((GroupSelectionTreeView)globalTree).SetGroupSelection(active, selected);
            ((GroupSelectionTreeView)quickTree).SetGroupSelection(active, selected);
        }

        private void globalTree_ItemDrag(object sender, ItemDragEventArgs e)
        {
            var node = e.Item as TreeNode;
            uint vob;
            if (!TryGetVobNode(node, out vob)) return;

            try
            {
                DoDragDrop(node, DragDropEffects.Move);
            }
            finally
            {
                ClearDragFeedback();
            }
        }

        private void globalTree_DragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(TreeNode)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        private void globalTree_DragOver(object sender, DragEventArgs e)
        {
            var sourceNode = e.Data.GetData(typeof(TreeNode)) as TreeNode;
            Point point = globalTree.PointToClient(new Point(e.X, e.Y));
            TreeNode targetNode = globalTree.GetNodeAt(point);
            bool insertAtParentLevel;
            TreeNode parentNode = GetDropParentNode(targetNode, point, out insertAtParentLevel);
            e.Effect = CanChangeParent(sourceNode, parentNode) ? DragDropEffects.Move : DragDropEffects.None;

            if (e.Effect == DragDropEffects.None)
            {
                ClearDragFeedback();
                return;
            }

            if (insertAtParentLevel)
            {
                if (targetNode != null)
                {
                    DrawInsertionLine(targetNode, point.Y < targetNode.Bounds.Top + targetNode.Bounds.Height / 2
                        ? targetNode.Bounds.Top
                        : targetNode.Bounds.Bottom);
                }
                else
                {
                    ClearInsertionLine();
                }
                SetDragHoverNode(parentNode);
            }
            else
            {
                ClearInsertionLine();
                SetDragHoverNode(targetNode);
            }
        }

        private void globalTree_DragDrop(object sender, DragEventArgs e)
        {
            var sourceNode = e.Data.GetData(typeof(TreeNode)) as TreeNode;
            Point point = globalTree.PointToClient(new Point(e.X, e.Y));
            TreeNode targetNode = globalTree.GetNodeAt(point);
            bool insertAtParentLevel;
            TreeNode parentNode = GetDropParentNode(targetNode, point, out insertAtParentLevel);
            if (!CanChangeParent(sourceNode, parentNode)) return;

            uint child;
            TryGetVobNode(sourceNode, out child);
            uint parent = 0;
            if (parentNode != null)
                TryGetVobNode(parentNode, out parent);
            Imports.Extern_ChangeVobParent(child, parent);
            SelectMovedVob(child);
        }

        private void globalTree_DragLeave(object sender, EventArgs e)
        {
            ClearDragFeedback();
        }

        private void SetDragHoverNode(TreeNode node)
        {
            if (dragHoverNode != null)
            {
                dragHoverNode.BackColor = dragHoverBackColor;
                dragHoverNode.ForeColor = dragHoverForeColor;
            }

            dragHoverNode = node;
            if (dragHoverNode != null)
            {
                dragHoverBackColor = dragHoverNode.BackColor;
                dragHoverForeColor = dragHoverNode.ForeColor;
                dragHoverNode.BackColor = Theme.IsDark ? Theme.Accent : SystemColors.Highlight;
                dragHoverNode.ForeColor = Theme.IsDark ? Theme.FgPrimary : SystemColors.HighlightText;
            }
        }

        private void ClearDragFeedback()
        {
            SetDragHoverNode(null);
            ClearInsertionLine();
        }

        private void SelectMovedVob(uint vob)
        {
            TreeEntry entry;
            if (!globalEntries.TryGetValue(vob, out entry) || entry.node == null) return;

            globalTree.SelectedNode = entry.node;
            entry.node.EnsureVisible();
        }

        private static TreeNode GetDropParentNode(TreeNode targetNode, Point point, out bool insertAtParentLevel)
        {
            insertAtParentLevel = targetNode == null;
            if (targetNode == null) return null;

            const int edgeSize = 5;
            insertAtParentLevel = point.Y <= targetNode.Bounds.Top + edgeSize
                || point.Y >= targetNode.Bounds.Bottom - edgeSize;
            if (!insertAtParentLevel) return targetNode;

            uint parentVob;
            return TryGetVobNode(targetNode.Parent, out parentVob) ? targetNode.Parent : null;
        }

        private void DrawInsertionLine(TreeNode targetNode, int y)
        {
            ClearInsertionLine();
            if (targetNode == null) return;

            dragInsertionLineStart = globalTree.PointToScreen(new Point(targetNode.Bounds.Left, y));
            dragInsertionLineEnd = globalTree.PointToScreen(new Point(globalTree.ClientSize.Width - 3, y));
            ControlPaint.DrawReversibleLine(dragInsertionLineStart.Value, dragInsertionLineEnd.Value, Color.White);
        }

        private void ClearInsertionLine()
        {
            if (!dragInsertionLineStart.HasValue || !dragInsertionLineEnd.HasValue) return;

            ControlPaint.DrawReversibleLine(dragInsertionLineStart.Value, dragInsertionLineEnd.Value, Color.White);
            dragInsertionLineStart = null;
            dragInsertionLineEnd = null;
        }

        private static bool CanChangeParent(TreeNode sourceNode, TreeNode targetNode)
        {
            uint child;
            if (!TryGetVobNode(sourceNode, out child)) return false;
            if (targetNode == null) return true;

            uint parent;
            if (!TryGetVobNode(targetNode, out parent)) return false;
            if (child == parent || sourceNode.Parent == targetNode) return false;

            for (var node = targetNode.Parent; node != null; node = node.Parent)
            {
                if (node == sourceNode) return false;
            }

            return true;
        }

        private static bool TryGetVobNode(TreeNode node, out uint vob)
        {
            vob = 0;
            if (node == null || node.Tag == null || node.Tag.ToString() == Constants.TAG_FOLDER) return false;
            return UInt32.TryParse(node.Tag.ToString(), out vob) && vob != 0;
        }

        public void UpdateLang()
        {
            UpdateGroupSelectionTip();
            this.Text = Localizator.Get("WIN_TREE_TITLE");
            buttonCollapse.Text = Localizator.Get("buttonCollapse");
            buttonExpand.Text = Localizator.Get("buttonExpand");
            buttonTreeSort.Text = Localizator.Get("buttonTreeSort");

            toolStripMenuItem2.Text = Localizator.Get("CONTEXTMENU_TREE_INSERT_VOBTREE_PARENT");
            вставитьVobTreeГлобальноToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_INSERT_VOBTREE_GLOBAL");
            toolStripMenuItem1.Text = Localizator.Get("CONTEXTMENU_TREE_SAVE_VOBTREE");
            удалитьВобToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_REMOVE_VOB");
            //---------------------------------
            makeParentOfSelectedVobsToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_PARENT_SELECTED");
            сделатьРодителемДляНовыхВобовToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_ADD_PARENT");
            очиститьРодителяДляВобовToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_REMOVE_PARENT");
            AddQuickVobToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_TREE_ADD_VOB");
            //---------------------------------
            toolStripMenuRestorePos.Text = Localizator.Get("CONTEXTMENU_TREE_RESTORE_POS");
            tempInvisibleToolStrip.Text = Localizator.Get("CONTEXTMENU_TREE_REPLACE_FROM_PARENT");


            SaveVisualTofileCommon.Text = Localizator.Get("CONTEXTMENU_SAVE_VISUAL_TO_FILE");
            allChildrenVobsToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_SAVE_VISUAL_TO_FILE_CHILDREN");
            onlyParentVobToolStripMenuItem.Text = Localizator.Get("CONTEXTMENU_SAVE_VISUAL_TO_FILE_ONLY_PARENT");



            tabControlObjectList.TabPages[0].Text = Localizator.Get("TAB_PAGE_OBJECTS");
            tabControlObjectList.TabPages[1].Text = Localizator.Get("QUICKVOBS_ACCESS");
            // tabControlObjectList.TabPages[2].Text = Localizator.Get("TAB_PAGE_MATERIALS");

            contextMenuQuick.Items[0].Text = Localizator.Get("CONTEXTMENU_TREE_REMOVE_PARENT");
            contextMenuQuick.Items[1].Text = Localizator.Get("CONTEXTMENU_FAST_REMOVE_VOB");
            contextMenuQuick.Items[2].Text = Localizator.Get("CONTEXTMENU_TREE_CREATE_CAMERA_START_POS");
            /*
            buttonCollapseMatTree.Text = Localizator.Get("buttonCollapse");
            buttonExpandMatTree.Text = Localizator.Get("buttonExpand");
            buttonSortMatTree.Text = Localizator.Get("buttonTreeSort");
            */
        }

        

  
        public static int CreateAndGetFolder(string className)
        {

            //ConsoleEx.WriteLineYellow("CreateAndGetFolder: " + className);

            if (_folderCache.TryGetValue(className, out TreeNode existingNode))
            {
                //ConsoleEx.WriteLineYellow("\tCache: " + className);
                
                // Checking if this node really exists!
                if (existingNode.TreeView != null)
                    return existingNode.Index;
                else
                    _folderCache.Remove(className); 

            }
                

            // Not in cache? Look for in (a new entry)
            TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Text == className && nodes[i].Tag is Constants.TAG_FOLDER)
                {
                    //ConsoleEx.WriteLineYellow("\tList: " + className);
                    _folderCache[className] = nodes[i];
                    return nodes[i].Index;
                }
            }


            TreeNode newNode = nodes.Add(className);
            newNode.Tag = Constants.TAG_FOLDER;
            newNode.ImageIndex = 0;
            newNode.SelectedImageIndex = 0;

            _folderCache[className] = newNode;

            //ConsoleEx.WriteLineYellow("\tNew: " + className);

            return newNode.Index;

        }


        public static int CreateAndGetFolderQuickTree(string className)
        {
            TreeNodeCollection nodes = SpacerNET.objTreeWin.quickTree.Nodes;

            int classNameFoundPos = -1;

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Text == className)
                {
                    classNameFoundPos = i;
                    break;
                }
            }

            if (classNameFoundPos == -1)
            {

                TreeNode newNode = nodes.Add(className);
                newNode.Tag = Constants.TAG_FOLDER;
                newNode.ImageIndex = 0;
                newNode.SelectedImageIndex = 0;

                classNameFoundPos = newNode.Index;

                //ConsoleEx.WriteLineRed("CreateAndGetFolderQuickTree New: " + className);
            }

            return classNameFoundPos;
        }


        public static int noParentCount = 0;

        public static void ApplyNodeImage(string className, TreeNode node, bool isNew=false)
        {
            if (isNew)
            {
                node.ImageIndex = 3;
                node.SelectedImageIndex = 3;
                return;
            }
            /*
            if (className == "zCVobWaypoint" || className == "zCVobSpot")
            {
                node.ImageIndex = 1;
                node.SelectedImageIndex = 1;
            }
            else
            */
           // {
                node.ImageIndex = 1;
                node.SelectedImageIndex = 1;
           // }

            if (node.Tag.ToString() == Constants.TAG_FOLDER)
            {
                node.ImageIndex = 0;
                node.SelectedImageIndex = 0;
            }

        }

        [DllExport]
        public static void CreateTree()
        {

            // Temporary list for our data
            var nodesTreeData = new Dictionary<string, TreeNode>();

            //  Folders nodes
            foreach (var className in globalEntries.Values.Select(e => e.className).Distinct())
            {
                //new node for FOLDER
                var newNode = new TreeNode(className)
                {
                    ImageIndex = 0,
                    SelectedImageIndex = 0,
                    Tag = Constants.TAG_FOLDER
                };

                nodesTreeData[className] = newNode;
            }

            // Creating main tree of nodes
            foreach (var entry in globalEntries.Values)
            {
                var newNode = new TreeNode(entry.name)
                {
                    Tag = entry.zCVob,
                    ImageIndex = 1,
                    SelectedImageIndex = 1
                };

                //Parent node
                TreeNode parentNode = null;

                // if it is levelCompo, OR vob has no parent (WP), OR parent is LevelCompo => just add it in FOLDER
                if (entry.isLevel || entry.parent == 0 || (entry.parentEntry != null && entry.parentEntry.isLevel))
                {
                    parentNode = nodesTreeData[entry.className];
                }
                else if (entry.parentEntry != null)
                {
                    // if it is a vob inside another vob
                    if (!entry.parentEntry.isLevel)
                    {
                        if (entry.parentEntry.node == null)
                        {
                            noParentCount++;
                            ConsoleEx.WriteLineRed(noParentCount + " ParentNode " + Utils.ToHex(entry.parent) + " is null: " + entry.name);
                            continue;
                        }

                        parentNode = entry.parentEntry.node;
                    }
                }
                else
                {
                    noParentCount++;
                    ConsoleEx.WriteLineRed(noParentCount + " ParentEntry " + Utils.ToHex(entry.parent) + " is null: " + entry.name);
                    continue;
                }

                parentNode.Nodes.Add(newNode);
                newNode.Tag = entry.zCVob;
                entry.node = newNode;
            }

            var globalTree = SpacerNET.objTreeWin.globalTree;
            Helper.BeginUpdateFast(globalTree);
            try
            {
                foreach (var entry in nodesTreeData.Values)
                {
                    if (entry.Nodes.Count > 0)
                    {
                        globalTree.Nodes.Add(entry);
                    }
                }
            }
            finally
            {
                Helper.EndUpdateFast(globalTree);
            }

            Console.WriteLine($"Total entries: {globalEntries.Count}, No parent cases: {noParentCount}");


            /*
            noParentCount = 0;

            foreach (var entry in globalEntries)
            {
                AddVobToNodes(entry.Value);
            }

            ConsoleEx.WriteLineGreen("Tree is ready. GlobalEntries count: " + globalEntries.Count);
            */

        }

        public static void AddVobToNodes(TreeEntry entry)
        {
            TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

            string className = entry.className;

            int classNameFoundPos = -1;

            classNameFoundPos = CreateAndGetFolder(className);

            // levelCompo or a vob without a parent
            if (entry.isLevel || entry.parent == 0)
            {
                TreeNode node = nodes[classNameFoundPos].Nodes.Add(entry.name);
                node.Tag = entry.zCVob;
                
                entry.node = node;

                ApplyNodeImage(className, node);

            }
            else if (entry.parentEntry != null)
            {
                if (!entry.parentEntry.isLevel)
                {
                    TreeNode parentNode = entry.parentEntry.node;

                    if (parentNode == null)
                    {
                        noParentCount++;


                        ConsoleEx.WriteLineRed(noParentCount + " ParentNode " + Utils.ToHex(entry.parent) + " is null: " + entry.name);
                        return;
                    }


                    string name = entry.name; //entry.zCVob + " " + entry.name + "[" + entry.parent + "]"
                                              //Console.WriteLine("Parent ok");

                    TreeNode node = parentNode.Nodes.Add(name);
                    node.Tag = entry.zCVob;
                    node.ImageIndex = 1;
                    node.SelectedImageIndex = 1;
                    entry.node = node;
                    ApplyNodeImage(className, node);


                }
                else
                {
                    string name = entry.name; //"!!! : " + entry.zCVob + " " + entry.name + "[" + entry.parent + "]"


                    TreeNode node = nodes[classNameFoundPos].Nodes.Add(name);
                    node.Tag = entry.zCVob;
                    node.ImageIndex = 1;
                    node.SelectedImageIndex = 1;
                    entry.node = node;
                    ApplyNodeImage(className, node);
                }

            }
            else
            {
                noParentCount++;


                ConsoleEx.WriteLineRed(noParentCount + " ParentEntry " + Utils.ToHex(entry.parent) + " is null: " + entry.name);


                Utils.WriteToFile(String.Format("AddVobToNodes: Parent entry is null, parent {0}, name {1}", entry.parent, entry.name));
            }

        }




        [DllExport]

        public static void ClearSelectedObjectInObjTree()
        {
            SpacerNET.objTreeWin.globalTree.SelectedNode = null;
        }


        [DllExport]
        public static void ClearAllEntries()
        {
            var globalTree = SpacerNET.objTreeWin.globalTree;
            var quickTree = SpacerNET.objTreeWin.quickTree;
            bool globalUpdateStarted = false;
            bool quickUpdateStarted = false;
            try
            {
                Helper.BeginUpdateFast(globalTree);
                globalUpdateStarted = true;
                Helper.BeginUpdateFast(quickTree);
                quickUpdateStarted = true;

                globalTree.Nodes.Clear();
                quickTree.Nodes.Clear();
               // SpacerNET.objTreeWin.matTree.Nodes.Clear();

                globalEntries.Clear();
                matEntries.Clear();
                quickVobMan.Clear();
                _folderCache.Clear();
                tempEntries.Clear();

                //SpacerNET.objTreeWin.tabControlObjectList.SelectedIndex = 0;

                CreateAndGetFolderQuickTree(Localizator.Get("QUICKVOBS_PARENT"));
                CreateAndGetFolderQuickTree(Localizator.Get("QUICKVOBS_ACCESS"));
            }
            finally
            {
                if (quickUpdateStarted)
                    Helper.EndUpdateFast(quickTree);
                if (globalUpdateStarted)
                    Helper.EndUpdateFast(globalTree);
            }
        }




        // updating the parent of an existing vob
        [DllExport]
        public static void updateParentAddNode(uint ptr, uint ptrParent)
        {
            if (ptr == 0)
            {
                return;
            }

            TreeEntry entryParent = null;
            TreeEntry entry = null;

            bool debug = false; // debug output to console
            bool timing = false; // timing output to console (diagnosing slow conversion)
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                entryParent = globalEntries
                    .Where(x => x.Value.zCVob == ptrParent)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();

                entry = globalEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();
            }
            catch
            {
                Utils.Error("updateParentAddNode fail. No parent found. Addr vob: " + Utils.ToHex(ptr));
            }

            long tScan = sw.ElapsedMilliseconds;

            if (debug && (entry == null || entryParent == null))
            {
                ConsoleEx.WriteLineGreen("[XFER] addNode: vob=" + Utils.ToHex(ptr)
                    + " parent=" + Utils.ToHex(ptrParent)
                    + " entry=" + (entry != null ? "ok" : "NULL")
                    + " entryParent=" + (entryParent != null ? "ok(" + entryParent.name + ")" : "NULL"));
            }

            if (entryParent != null && entry != null)
            {
                ConsoleEx.WriteLineGreen("Обновляю родителя для воба: " + entry.name);

                // detach from the old parent first: a stale childs reference makes
                // RemoveChildNodesRecursive(old parent) delete the already moved node
                // (convert of nested vobs: children move to the new vob before the
                // old one is removed). Always remove before re-add, including the
                // same-parent case: recursive parent updates would otherwise append
                // duplicates of children already listed in the parent
                if (entry.parentEntry != null)
                {
                    bool wasListed = entry.parentEntry.childs.Remove(entry);

                    if (debug)
                    {
                        ConsoleEx.WriteLineGreen("[XFER] addNode: vob=" + Utils.ToHex(ptr)
                            + " detach from old parent " + Utils.ToHex(entry.parent)
                            + " (" + (wasListed ? "was listed" : "NOT listed") + ")");
                    }
                }

                entry.parent = ptrParent;
                entry.parentEntry = entryParent;
                entryParent.childs.Add(entry);

                TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

                AddVobToNodes(entry);


                Utils.AddInfoUserAction("[~]: " + Localizator.Get("PARENT_CHANGE_OK")
                    + " " + entry.ToString(), Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkViolet);
            }

            
            //ConsoleEx.WriteLineGreen("Всего вобов в списке: " + globalEntries.Count);
            countNodeView = 0;
            //CalcNodesCount(SpacerNET.objTreeWin.globalTree.Nodes);
           // ConsoleEx.WriteLineGreen("C#: Всего узлов TreeView: " + countNodeView);

            if (timing)
                ConsoleEx.WriteLineGreen("[XFER] addNode: vob=" + Utils.ToHex(ptr)
                    + " scanMs=" + tScan
                    + " nodeMs=" + (sw.ElapsedMilliseconds - tScan)
                    + " totalMs=" + sw.ElapsedMilliseconds);

        }
        [DllExport]
        public static void UpdateParentRemoveNode(uint ptr)
        {
            if (ptr == 0)
            {
                return;
            }

            TreeEntry entry = null;


            //ConsoleEx.WriteLineGreen("UpdateParentRemoveNode");

            try
            {
                entry = globalEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();
        
            }
            catch
            {
                Utils.Error("C#: UpdateParentRemoveNode fail. No vob found in globalList. Addr: " + Utils.ToHex(ptr));
            }

            if (entry != null)
            {
                if (entry.node != null)
                {
                    entry.node.Remove();

                    if (entry.parentEntry != null)
                    {
                        entry.parentEntry.childs.Remove(entry);
                    }
                }
                else
                {
                    ConsoleEx.WriteLineGreen("UpdateParentRemoveNode: entry.node is null (already detached): " + Utils.ToHex(ptr));
                }
            }
            else
            {
                ConsoleEx.WriteLineGreen("UpdateParentRemoveNode: no entry found for vob: " + Utils.ToHex(ptr));
            }
        }



        [DllExport]
        public static void UpdateVobName(uint ptr)
        {
            if (ptr == 0)
            {
                return;
            }

            Stopwatch s = new Stopwatch();
            s.Start();

            string name = Imports.Stack_PeekString();

            TreeEntry entry = null;

            try
            {
                entry = globalEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();
            }
            catch
            {
                ConsoleEx.WriteLineRed("UpdateName fail. No vob found in globalList. Addr: " + Utils.ToHex(ptr));

                Utils.WriteToFile(String.Format("UpdateName: No vob found in globalList addr: {0}, name {1}", Utils.ToHex(ptr), name));
            }


            if (entry != null)
            {
                if (entry.node != null)
                {
                    entry.name = name;
                    entry.node.Text = name;
                    SpacerNET.objTreeWin.globalTree.SelectedNode = entry.node;
                }
            }


            ConsoleEx.WriteLineGreen("UpdateName for vob: " + Utils.ToHex(ptr));


        }


        [DllExport]
        public static void SelectNode(uint ptr)
        {
            TreeEntry entry = null;


            entry = globalEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();

            if (entry != null)
            {
                if (entry.node != null)
                {
                    SpacerNET.objTreeWin.globalTree.SelectedNode = entry.node;
                    SpacerNET.objTreeWin.globalTree.SelectedNode.Expand();
                }
            }
        }



        [DllExport]
        public static void OnSelectMaterial(uint ptr)
        {
            /*
            if (ptr == 0)
            {
                return;
            }

            //ConsoleEx.WriteLineGreen("OnSelectMaterial: " + Utils.ToHex(ptr));


            TreeEntry entry = null;


            entry = matEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();

            if (entry != null)
            {
                if (entry.node != null)
                {
                    SpacerNET.objTreeWin.matTree.SelectedNode = entry.node;
                }
                else
                {
                    Utils.Error("OnSelectMaterial: entry.node is null, key/addr/vob is " + Utils.ToHex(ptr));
                }

            }
            else
            {
                Utils.Error("OnSelectMaterial: No key/addr/vob found in matEntries. Key: " + Utils.ToHex(ptr));
            }
            */
        }

        [DllExport]
        public static void OnSelectVob(uint ptr)
        {

            if (ptr == 0)
            {
                return;
            }

            TreeEntry entry = null;


            entry = globalEntries
                    .Where(x => x.Value.zCVob == ptr)
                    .Select(pair => pair.Value)
                    .FirstOrDefault();


           // ConsoleEx.WriteLineGreen("OnSelectVob: " + Utils.ToHex(ptr));


            if (entry != null)
            {
                if (entry.node != null)
                {
                    SpacerNET.objTreeWin.globalTree.SelectedNode = entry.node;

                    if (SpacerNET.objTreeWin.globalTree.Visible)
                    {
                        SpacerNET.objTreeWin.globalTree.SelectedNode.EnsureVisible();
                    }
                    
                }
                else
                {
                    Utils.Error("OnSelectVob: entry.node is null, key/addr/vob is " + Utils.ToHex(ptr));
                }
               
            }
            else
            {
                Utils.Error("OnSelectVob: No key/addr/vob found in globalList. Key: " + Utils.ToHex(ptr));
            }
        }


        // total nested entries that go with the subtree (for the batch removal log)
        static int CountEmbeddedChilds(TreeEntry entry)
        {
            int count = 0;

            for (int i = 0; i < entry.childs.Count; i++)
            {
                count += 1 + CountEmbeddedChilds(entry.childs[i]);
            }

            return count;
        }

        public static void RemoveChildNodesRecursive(TreeEntry entry)
        {
            bool debug = false; // debug output to console

            // iterate over a copy: the recursive call detaches itself from
            // entry.childs (see below), which would shift the loop otherwise
            var childsCopy = new List<TreeEntry>(entry.childs);

            for (int i = 0; i < childsCopy.Count; i++)
            {
                if (debug)
                {
                    ConsoleEx.WriteLineGreen("[RMR] cascade child: " + Utils.ToHex(childsCopy[i].zCVob)
                        + " \"" + childsCopy[i].name + "\" from parent " + Utils.ToHex(entry.zCVob)
                        + " node=" + (childsCopy[i].node != null ? "yes" : "NULL"));
                }

                RemoveChildNodesRecursive(childsCopy[i]);
            }

            if (entry.node != null)
            {
                //ConsoleEx.WriteLineGreen("Remove node: " + entry.node.Text + " Parent: " + Utils.ToHex(entry.parent));
                var entryQuick = quickVobMan.GetEntryByRealNode(entry.node);

                if (entryQuick != null)
                {
                    SpacerNET.objTreeWin.quickTree.Nodes.Remove(entryQuick.quickNode);
                    quickVobMan.Remove(entryQuick);
                    
                }
                entry.node.Remove();
            }
            else
            {
                //ConsoleEx.WriteLineGreen("Remove node failure. Node is null");
            }

            // detach from the parent's childs list: a dead entry left there produces
            // stale cascades on later removals (convert of nested vobs)
            if (entry.parentEntry != null)
            {
                entry.parentEntry.childs.Remove(entry);
            }

            entry.childs.Clear();
            entry.toDelete = true;
            entry.node = null;
        }

        static int countNodeView = 0;

        public static void CalcNodesCount(TreeNodeCollection nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                CalcNodesCount(nodes[i].Nodes);

                if (nodes[i].Tag != null && nodes[i].Tag.ToString() != Constants.TAG_FOLDER)
                {
                    countNodeView++;
                }

            }


        }

        [DllExport]
        public static void ReloadWaypoint()
        {
            //ConsoleEx.WriteLineGreen("C#: Перестраиваю список вейпоинтов в интерфейсе: Кол-во вобов в списке " + globalEntries.Count);

            var globalTree = SpacerNET.objTreeWin.globalTree;
            Helper.BeginUpdateFast(globalTree);
            try
            {
                foreach (var entry in tempEntries)
                {
                    AddVobToNodes(entry.Value);
                }

                IsWaypointReload = false;
                tempEntries.Clear();
            }
            finally
            {
                Helper.EndUpdateFast(globalTree);
            }

            //ConsoleEx.WriteLineGreen("C#: Дерево вейпоинтов обновлено заполнено. Всего записей: " + globalEntries.Count);
        }
        
        [DllExport]
        public static void ClearWaypoints()
        {

            //ConsoleEx.WriteLineGreen("C#: Начало очистки вейпоинтов: Кол-во вобов в списке " + globalEntries.Count);


            TreeNode node = SpacerNET.objTreeWin.globalTree.SelectedNode;

            // if a waypoint is selected, drop the selection: the node is going to be removed, and a node
            // that is still selected makes the tree throw
            if (node != null)
            {
                string tag = node.Tag.ToString();

                if (tag != Constants.TAG_FOLDER && tag.Length > 0)
                {
                    uint addr = Convert.ToUInt32(node.Tag);

                    if (globalEntries[addr].className == "zCVobWaypoint")
                    {
                        SpacerNET.objTreeWin.globalTree.SelectedNode = null;
                    }
                }
            }

         
            var waypointsNodesList = globalEntries
                        .Where(pair => pair.Value.className == "zCVobWaypoint")
                        .ToDictionary(pair => pair.Key, pair => pair.Value);



            var globalTree = SpacerNET.objTreeWin.globalTree;
            Helper.BeginUpdateFast(globalTree);
            try
            {
                foreach (var entry in waypointsNodesList)
                {
                    if (entry.Value.node != null)
                    {
                        entry.Value.node.Remove();
                    }
                }

                globalEntries = globalEntries
                            .Where(pair => pair.Value.className != "zCVobWaypoint")
                            .ToDictionary(pair => pair.Key, pair => pair.Value);


                IsWaypointReload = true;
                tempEntries.Clear();
            }
            finally
            {
                Helper.EndUpdateFast(globalTree);
            }
           // ConsoleEx.WriteLineGreen("Clean waypoints. All vobs count: " + globalEntries.Count);

        }

        // Batch mode: the engine wraps mass deletions in toggleUIElement(FALSE/TRUE). While the
        // batch is open, OnVobRemove only accumulates addresses; the tree/dictionary/lists are
        // updated once in EndVobRemovalBatch. Mass removal was O(all vobs * per-vob tree refresh).
        static int vobRemovalBatchDepth = 0;
        static readonly HashSet<uint> pendingVobRemoves = new HashSet<uint>();
        // set by the engine (OnConvertMode) while the search-and-convert loop runs:
        // AddInfoUserAction uses it to suppress per-vob log spam during conversion
        public static bool convertInProgress = false;
        static bool debugSelect = false; // debug output to console

        public static void BeginVobRemovalBatch()
        {
            vobRemovalBatchDepth++;
        }

        public static void EndVobRemovalBatch()
        {
            bool debug = false; // debug output to console

            if (vobRemovalBatchDepth > 0)
            {
                vobRemovalBatchDepth--;
            }

            if (vobRemovalBatchDepth > 0 || pendingVobRemoves.Count == 0)
            {
                if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: early return");
                return;
            }

            if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: start pending=" + pendingVobRemoves.Count);

            var globalTree = SpacerNET.objTreeWin.globalTree;
            var removedCount = 0;
            var embeddedCount = 0;

            Helper.BeginUpdateFast(globalTree);
            Helper.BeginUpdateFast(SpacerNET.objTreeWin.quickTree);
            try
            {
                // One scan for the whole batch, matching the per-vob search by entry address
                // (the dictionary key may differ from the entry's live vob address).
                var doomed = globalEntries
                        .Where(pair => pendingVobRemoves.Contains(pair.Value.zCVob) && !pair.Value.toDelete)
                        .Select(pair => pair.Value)
                        .ToList();

                if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: doomed=" + doomed.Count);

                foreach (var entry in doomed)
                {
                    if (!entry.toDelete)
                    {
                        // count nested children before removal (they go with the subtree);
                        // nested doomed entries are already toDelete by then - no double count
                        embeddedCount += CountEmbeddedChilds(entry);

                        RemoveChildNodesRecursive(entry);
                        removedCount++;
                    }
                }

                if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: tree nodes removed=" + removedCount);

                // One dictionary pass for the whole batch (was one per removed vob).
                globalEntries = globalEntries
                        .Where(pair => !pair.Value.toDelete)
                        .ToDictionary(pair => pair.Key, pair => pair.Value);
            }
            finally
            {
                Helper.EndUpdateFast(SpacerNET.objTreeWin.quickTree);
                Helper.EndUpdateFast(globalTree);
            }

            // Search results: one reverse pass instead of Contains+RemoveAt per vob.
            var searchList = SpacerNET.objectsWin.listBoxSearchResult;
            searchList.BeginUpdate();
            try
            {
                for (int i = ObjectsWin.searchResultVobsAddr.Count - 1; i >= 0; i--)
                {
                    if (pendingVobRemoves.Contains(ObjectsWin.searchResultVobsAddr[i]))
                    {
                        ObjectsWin.searchResultVobsAddr.RemoveAt(i);
                        searchList.Items.RemoveAt(i);
                    }
                }
            }
            finally
            {
                searchList.EndUpdate();
            }

            if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: pre vobList/errorForm");

            SpacerNET.vobList.OnVobDeleteBatch(pendingVobRemoves);
            SpacerNET.errorForm.OnRemoveVobBatch(pendingVobRemoves);

            // If the tree selection still points at a removed vob, deselect it: the final
            // AfterSelect below must not call Extern_SelectVobSync on a freed address.
            var selNode = globalTree.SelectedNode;
            if (selNode != null && selNode.Tag != null
                && pendingVobRemoves.Contains(Convert.ToUInt32(selNode.Tag.ToString())))
            {
                if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: selected node is a removed vob, deselecting");
                globalTree.SelectedNode = null;
            }

            pendingVobRemoves.Clear();

            if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: pre CleanProps");

            ObjectsWindow.CleanProps();

            if (debug) ConsoleEx.WriteLineGreen("[REMOVE] EndBatch: post CleanProps sel=" + (globalTree.SelectedNode != null));

            Utils.AddInfoUserAction("[-]: " + Localizator.Get("WIN_INFO_SHOW_ACTION_VOB_REMOVED")
                + " x" + removedCount, Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkRed);
            ConsoleEx.WriteLineGreen("OnVobRemove batch: removed " + removedCount
                + " (embedded " + embeddedCount + "), all vobs count: " + globalEntries.Count);

            if (globalTree.SelectedNode != null)
            {
                SpacerNET.objTreeWin.globalTree_AfterSelect(null, null);
            }
        }

        [DllExport]
        public static void OnVobRemove(uint vob)
        {
            if (vob == 0)
            {
                return;
            }

            if (vobRemovalBatchDepth > 0)
            {
                pendingVobRemoves.Add(vob);
                return;
            }

            bool timing = false; // timing output to console (diagnosing slow conversion)
            var sw = System.Diagnostics.Stopwatch.StartNew();

            TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

           // ConsoleEx.WriteLineGreen("OnVobRemove: " + Utils.ToHex(vob));
            //ConsoleEx.WriteLineGreen("All vobs count: " + globalEntries.Count);

            List<TreeEntry> entries = globalEntries
                    .Where(pair => pair.Value.zCVob == vob)
                    .Select(pair => pair.Value)
                    .ToList();

            long tScan = sw.ElapsedMilliseconds;


            //Console.WriteLine("Found entries with Vob value: " + entries.Count);

            if (entries.Count > 0)
            {
                TreeEntry entry = entries[0];
                Utils.AddInfoUserAction("[-]: " + Localizator.Get("WIN_INFO_SHOW_ACTION_VOB_REMOVED")
                    + ". " + entry.ToString(), Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkRed);

                Helper.BeginUpdateFast(SpacerNET.objTreeWin.globalTree);
                Helper.BeginUpdateFast(SpacerNET.objTreeWin.quickTree);
                try
                {
                    RemoveChildNodesRecursive(entry);

                    globalEntries = globalEntries
                            .Where(pair => !pair.Value.toDelete)
                            .ToDictionary(pair=>pair.Key, pair=>pair.Value);

                    if (globalEntries.ContainsKey(vob))
                    {
                        Utils.Error("WTF? I have removed the vob with such key: " + Utils.ToHex(vob) + " " + entry.name);
                    }

                    if (entries.Count > 1)
                    {
                        Utils.Error("Warning! I found more than 1 entries with same Vob addr! Count: " + entries.Count);
                    }
                }
                finally
                {
                    Helper.EndUpdateFast(SpacerNET.objTreeWin.quickTree);
                    Helper.EndUpdateFast(SpacerNET.objTreeWin.globalTree);
                }
            }
            else
            {
                ConsoleEx.WriteLineGreen("OnVobRemove: no entry found for vob: " + Utils.ToHex(vob));
            }

            long tTree = sw.ElapsedMilliseconds;

            // if we have this vob in search result, remove it from list / interface
            if (ObjectsWin.searchResultVobsAddr.Contains(vob))
            {
                int index = ObjectsWin.searchResultVobsAddr.IndexOf(vob);

                if (index >= 0)
                {
                    //ConsoleEx.WriteLineRed("Remove vob at index: " + index);

                    ObjectsWin.searchResultVobsAddr.RemoveAt(index);
                    SpacerNET.objectsWin.listBoxSearchResult.Items.RemoveAt(index);
                }
            }

            SpacerNET.errorForm.OnRemoveVob(vob);
            SpacerNET.vobList.OnVobDelete(vob);
            ObjectsWindow.CleanProps();

            long tMisc = sw.ElapsedMilliseconds;

            if (timing)
                ConsoleEx.WriteLineGreen("[REMOVE] OnVobRemove: vob=" + Utils.ToHex(vob)
                    + " scanMs=" + tScan
                    + " treeMs=" + (tTree - tScan)
                    + " miscMs=" + (tMisc - tTree)
                    + " totalMs=" + tMisc);

            ConsoleEx.WriteLineGreen("OnVobRemove: All vobs count: " + globalEntries.Count);
            countNodeView = 0;
            //CalcNodesCount(SpacerNET.objTreeWin.globalTree.Nodes);
            //ConsoleEx.WriteLineGreen("All TreeView nodes count: " + countNodeView);
            
            //Console.WriteLine("=============================");
            

            if (SpacerNET.objTreeWin.globalTree.SelectedNode != null)
            {
                SpacerNET.objTreeWin.globalTree_AfterSelect(null, null);
            }
        }

       
        [DllExport]
        public static void OnVobInsert(uint vob, uint parent, int isNodeBlocked, int isSelect)
        {
            string name = Imports.Stack_PeekString();
            string className = Imports.Stack_PeekString();
            bool select = Convert.ToBoolean(isSelect);

            TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

          //  ConsoleEx.WriteLineYellow("\nOnVobInsert: " + name);
            int classNameFoundPos = -1;

            classNameFoundPos = CreateAndGetFolder(className);

            //ConsoleEx.WriteLineYellow(String.Format("OnVobInsert() -> className: {0} pos: {1}", className, classNameFoundPos));

            TreeEntry entry = new TreeEntry();


            entry.name = name;
            entry.parent = parent;
            entry.zCVob = vob;
            entry.className = className;
            entry.isLevel = entry.className == "zCVobLevelCompo";

            if (globalEntries.ContainsKey(vob))
            {
                TreeEntry stale = globalEntries[vob];

                // Address reuse during a removal batch (convert): the vob at this
                // address was removed earlier in the same batch - its entry is
                // still pending in globalEntries (OnVobRemove only queues it) -
                // and the new vob (SearchDoConvert: CreateNewInstance, same class
                // => same allocation size) got this address back from the heap.
                // This is NOT a real collision: drop the stale entry (tree node +
                // parent link) and insert the new vob in its place.
                if (pendingVobRemoves.Contains(vob))
                {
                    RemoveChildNodesRecursive(stale);
                    globalEntries.Remove(vob);
                }
                else
                {

                    string msg = "==============================\nОшибка! Пытаюсь добавить воб "
                        + Utils.ToHex(vob)
                        + ", но такой адрес-ключ уже есть в globalEntries!"
                        + "\nNewVob: " + stale.name
                        + " addr: zCVob = "
                        + Utils.ToHex(stale.zCVob)
                        + ", Parent: " + Utils.ToHex(stale.parent)
                        + ", ChildrenCount: " + stale.childs.Count
                        + ", ToDelete: " + stale.toDelete;


                    msg += "\nglobalEntries Count: " + globalEntries.Count.ToString();


                    countNodeView = 0;
                    CalcNodesCount(SpacerNET.objTreeWin.globalTree.Nodes);


                    msg += "\nNodes Count: " + countNodeView.ToString();

                    if (stale.node != null)
                    {
                        msg += "\nnode.text: " + stale.node.Text;
                        msg += ", node.Tag: " + Utils.ToHex(Convert.ToUInt32(stale.node.Tag.ToString()));
                    }

                    if (stale.parentEntry != null)
                    {
                        msg += "\nparentEntryName: " + stale.parentEntry.name;
                        msg += ", parentEntryClassName: " + stale.parentEntry.className;
                        msg += ", parentEntryAddr: " + Utils.ToHex(stale.parentEntry.zCVob);
                    }

                    msg += "\n==============================";

                    Utils.Error(msg);

                    MessageBox.Show(msg);
                    return;
                }
            }

            globalEntries.Add(vob, entry);




            TreeEntry foundEntry = null;

            try
            {
                foundEntry = globalEntries[entry.parent];
            }
            catch
            {
                foundEntry = null;

                //ConsoleEx.WriteLineRed("C#: OnVobInsert. Can't found parent entry!");
                //Utils.WriteToFile("C#: OnVobInsert. Can't found parent entry!");
            }
            
            if (foundEntry != null)
            {
                entry.parentEntry = foundEntry;
                foundEntry.childs.Add(entry);
            }
            

            if (parent == 0)
            {
                TreeNode node = nodes[classNameFoundPos].Nodes.Add(name);
                node.Tag = vob;
                entry.node = node;
                ApplyNodeImage(className, node, true);

                
                if (select)
                {
                    SpacerNET.objTreeWin.globalTree.SelectedNode = node;
                }
                else
                {
                    //ConsoleEx.WriteLineRed("No select parent == 0");
                }
               
                
                
                //Console.WriteLine("OnVobInsert globally: " + name + " parent: " + Utils.ToHex(parent) + " className: " + className);
            }
            else if (entry.parentEntry != null)
            {
                if (entry.parentEntry.node != null)
                {
                    TreeNode node = null;

                    if (entry.parentEntry.isLevel)
                    {
                        node = nodes[classNameFoundPos].Nodes.Add(name);
                    }
                    else
                    {
                        node = entry.parentEntry.node.Nodes.Add(name);
                    }

                    node.Tag = vob;
                    entry.node = node;
                    ApplyNodeImage(className, node, true);


                    if (select)
                    {
                        SpacerNET.objTreeWin.globalTree.SelectedNode = node;
                    }
                    else
                    {
                        //ConsoleEx.WriteLineRed("No select");
                    }



                }
                else
                {

                    string msg = "OnVobInsert: parent node is null. Vob  "
                    + entry.parentEntry.name;


                    Utils.Error(msg);
                }

            }
            else
            {
                Utils.Error("OnVobInsert: parent entry is null. vob=" + Utils.ToHex(vob)
                    + " parent=" + Utils.ToHex(parent) + " class=" + className);
            }

            Utils.AddInfoUserAction("[+]: " + Localizator.Get("WIN_INFO_SHOW_ACTION_VOB_INSERTED") 
                + ". " + entry.ToString(), Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkRed);

            ConsoleEx.WriteLineGreen("Vobs count: " + globalEntries.Count);

            /*
            countNodeView = 0;
            CalcNodesCount(SpacerNET.objTreeWin.globalTree.Nodes);
            ConsoleEx.WriteLineGreen("TreeView Nodes count: " + countNodeView);
            */
        }


       

        [DllExport]
        public static void AddGlobalEntry(uint vob, uint parent)
        {

            string name = Imports.Stack_PeekString();
            string className = Imports.Stack_PeekString();


            TreeNodeCollection nodes = SpacerNET.objTreeWin.globalTree.Nodes;

            TreeEntry entry = new TreeEntry();

            entry.name = name;
            entry.parent = parent;

            entry.zCVob = vob;
            entry.className = className;
            entry.isLevel = entry.className == "zCVobLevelCompo";


            try
            {
                globalEntries.Add(vob, entry);

                if (IsWaypointReload)
                {
                    tempEntries.Add(vob, entry);
                }
            }
            catch
            {

                Utils.Error("AddGlobalEntry: Key exists!: Key: " + Utils.ToHex(vob) + ", Name: " + name + " Parent: " + Utils.ToHex(parent));
            }
            

            if (entry.parent == 0)
            {
                return;
            }

            TreeEntry foundEntry = null;

            try
            {
                foundEntry = globalEntries[entry.parent];
            }
            catch
            {
                foundEntry = null;

                Utils.Error("AddGlobalEntry: Не смог найти entry.parent!: " + Utils.ToHex(vob) + ", Name: " + name + " Parent: " + Utils.ToHex(entry.parent));

            }
           

            if (foundEntry != null)
            {
                entry.parentEntry = foundEntry;
                foundEntry.childs.Add(entry);
            }
        }


      

        private void buttonCollapse_Click(object sender, EventArgs e)
        {
            if (Imports.Extern_IsWorldLoaded() == 0)
            {
                return;
            }

            Helper.BeginUpdateFast(globalTree);

            globalTree.CollapseAll();

            Helper.EndUpdateFast(globalTree);

        }

        private void buttonExpand_Click(object sender, EventArgs e)
        {
            if (Imports.Extern_IsWorldLoaded() == 0)
            {
                return;
            }

            Helper.BeginUpdateFast(globalTree);

            globalTree.ExpandAll();

            Helper.EndUpdateFast(globalTree);


           
        }

        private void ObjTree_FormClosing(object sender, FormClosingEventArgs e)
        {
            this.Hide();
            e.Cancel = true;
            SpacerNET.form.SetIconActive("objlist", false);
        }


        


        private void globalTree_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_VOBCATALOG_POLYSELECT_TURNOFF"));
                Imports.Extern_PrintRed();
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

           


            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            

            uint addr = Convert.ToUInt32(node.Tag);

            ConsoleEx.WriteLineGreen("OnSelectDoubleClick node: vob " + Utils.ToHex(addr));

            Imports.Extern_SelectVob(addr);
            SpacerNET.form.Focus();
        }

        private void globalTree_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                return;
            }

            // During a removal batch the engine already freed the removed vobs: selecting a
            // neighboring (not yet removed) node would call Extern_SelectVobSync on a dangling
            // address -> AV in Gothic2.exe. Skip native selection until the batch is done.
            if (vobRemovalBatchDepth > 0 || pendingVobRemoves.Count > 0)
            {
                if (debugSelect) ConsoleEx.WriteLineGreen("[REMOVE] AfterSelect skipped: removal batch active");
                return;
            }

            TreeView tree = sender as TreeView;

            if (nextAfterEventBlocked)
            {
                ConsoleEx.WriteLineGreen("AfterSelect event was aborted.");
                nextAfterEventBlocked = false;

                if (lastSelectedNode != null)
                {
                    tree.SelectedNode = lastSelectedNode;
                }

                return;
            }
           
            TreeNode node = globalTree.SelectedNode;

            if (node == null || node.Tag == null) return;
            if (previousSelectedNode != null)
            {
                if (previousSelectedNode.Tag.ToString() == Constants.TAG_FOLDER)
                {
                    previousSelectedNode.SelectedImageIndex = 0;
                }
                else
                {
                    previousSelectedNode.SelectedImageIndex = 1;
                }
                
            }

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            node.SelectedImageIndex = 4;



           

            uint addr = Convert.ToUInt32(node.Tag);

           // ConsoleEx.WriteLineGreen("AfterSelect node: vob " + Utils.ToHex(addr));

            if (node.Text.Contains("zCVobWaypoint") || node.Text.Contains("zCVobSpot"))
            {
               // ObjectsWin.ChangeTab(4);
            }

            if (!SpacerNET.form.IsMultiSelectionMode)
            {
                Imports.Extern_SelectVobSync(addr);
                SpacerNET.form.Focus();
            }
        }

        private void toolStripMenuItem1_Click(object sender, EventArgs e)
        {
            if (SpacerNET.objTreeWin.globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            saveFileDialogVobTree.Filter = Constants.FILE_FILTER_OPEN_VOBTREE;



            Imports.Stack_PushString("treeVobPath");
            Imports.Extern_GetSettingStr();
            string path = Imports.Stack_PeekString();

            string fileName = SpacerNET.objTreeWin.globalTree.SelectedNode.Text;

            //MessageBox.Show(path);


            saveFileDialogVobTree.InitialDirectory = Utils.GetInitialDirectory(path);


            saveFileDialogVobTree.RestoreDirectory = true;
            saveFileDialogVobTree.FileName = fileName + ".ZEN";

            //Imports.Extern_BlockMouse(true);

            if (saveFileDialogVobTree.ShowDialog(this) == DialogResult.OK)
            {



                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(saveFileDialogVobTree.FileName))));
                Imports.Stack_PushString("treeVobPath");
                Imports.Extern_SetSettingStr();


                string filePath = saveFileDialogVobTree.FileName;
                Imports.Stack_PushString(filePath);
                Imports.Extern_SaveVobTree();

               

                if (File.Exists(filePath))
                {
                    Imports.Stack_PushString(Localizator.Get("UNION_VOBTREE_SAVE"));
                    Imports.Extern_PrintGreen();

                    string fileNameForInfo = Path.GetFileName(filePath);

                    SpacerNET.form.AddText("[->] " + Localizator.Get("UNION_VOBTREE_SAVE") + " | " + fileNameForInfo, Color.Green);

                }
                else
                {
                    Imports.Stack_PushString(Localizator.Get("UNION_VOBTREE_SAVE_ERROR"));
                    Imports.Extern_PrintRed();

                    
                    string fileNameForInfo = Path.GetFileName(filePath);

                    SpacerNET.form.AddText("[->] " + Localizator.Get("UNION_VOBTREE_SAVE_ERROR") + " | " + fileNameForInfo, Color.FromArgb(255, 255, 0, 0));
                }
                    
            }
            
        }

        private void toolStripMenuItem2_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            openFileDialogVobTree.Filter = Constants.FILE_FILTER_OPEN_VOBTREE;
    


            Imports.Stack_PushString("treeVobPath");
            Imports.Extern_GetSettingStr();
            string path = Imports.Stack_PeekString();

            string fileName = SpacerNET.objTreeWin.globalTree.SelectedNode.Text;

            //MessageBox.Show(path);

            openFileDialogVobTree.InitialDirectory = Utils.GetInitialDirectory(path);

            openFileDialogVobTree.RestoreDirectory = true;

            //Imports.Extern_BlockMouse(true);

            if (openFileDialogVobTree.ShowDialog(this) == DialogResult.OK)
            {
                bool insertNearCamera = false;

                DialogResult dialogResult = MessageBox.Show(Localizator.Get("WIN_MSG_CONFIRM_PLACENEARCAM"), Localizator.Get("WIN_MSG_CONFIRM_INSERTVOBTREE"), MessageBoxButtons.YesNo);
                if (dialogResult == DialogResult.Yes)
                {
                    insertNearCamera = true;
                }
                else if (dialogResult == DialogResult.No)
                {
                    insertNearCamera = false;
                }

                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialogVobTree.FileName))));
                Imports.Stack_PushString("treeVobPath");
                Imports.Extern_SetSettingStr();


                string filePath = openFileDialogVobTree.FileName;
                Imports.Stack_PushString(filePath);
                Imports.Extern_OpenVobTree(false, insertNearCamera);

                string fileNameForInfo = Path.GetFileName(filePath);

                SpacerNET.form.AddText("[+] " + Localizator.Get("UNION_VOBTREE_INSERT") + " | " + fileNameForInfo, 
                    Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.FromArgb(255, 255, 0, 0));

            }

            
        }

        private void вставитьVobTreeГлобальноToolStripMenuItem_Click(object sender, EventArgs e)
        {


            openFileDialogVobTree.Filter = Constants.FILE_FILTER_OPEN_VOBTREE;



            Imports.Stack_PushString("treeVobPath");
            Imports.Extern_GetSettingStr();
            string path = Imports.Stack_PeekString();

            string fileName = SpacerNET.objTreeWin.globalTree.SelectedNode.Text;

            //MessageBox.Show(path);

            openFileDialogVobTree.InitialDirectory = Utils.GetInitialDirectory(path);

            openFileDialogVobTree.RestoreDirectory = true;

            //Imports.Extern_BlockMouse(true);

            if (openFileDialogVobTree.ShowDialog(this) == DialogResult.OK)
            {
                bool insertNearCamera = false;

                DialogResult dialogResult = MessageBox.Show(Localizator.Get("WIN_MSG_CONFIRM_PLACENEARCAM"), Localizator.Get("WIN_MSG_CONFIRM_INSERTVOBTREE"), MessageBoxButtons.YesNo);
                if (dialogResult == DialogResult.Yes)
                {
                    insertNearCamera = true;
                }
                else if (dialogResult == DialogResult.No)
                {
                    insertNearCamera = false;
                }

                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialogVobTree.FileName))));
                Imports.Stack_PushString("treeVobPath");
                Imports.Extern_SetSettingStr();


                string filePath = openFileDialogVobTree.FileName;
                Imports.Stack_PushString(filePath);
                Imports.Extern_OpenVobTree(true, insertNearCamera);

                if (SpacerNET.objTreeWin.globalTree.SelectedNode != null)
                {
                    SpacerNET.objTreeWin.globalTree.SelectedNode.Expand();
                }

                string fileNameForInfo = Path.GetFileName(filePath);

                SpacerNET.form.AddText("[+] " + Localizator.Get("UNION_VOBTREE_INSERT") + " | " + fileNameForInfo, 
                    Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.FromArgb(255, 255, 0, 0));
            }
            
        }

        private void удалитьВобToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            SpacerNET.form.ToggleWindowOnTop(true);

            DialogResult dialogResult = MessageBox.Show(Localizator.Get("WIN_MSG_CONFIRM_REMOVEVOB"), Localizator.Get("WIN_MSG_CONFIRM"), MessageBoxButtons.YesNo);
            if (dialogResult == DialogResult.Yes)
            {
                
                uint vob = 0;

                uint.TryParse(tag, out vob);

                Imports.Extern_RemoveVob(vob);
            }

            SpacerNET.form.ToggleWindowOnTop(false);


        }

        private void globalTree_NodeMouseClick_1(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_VOBCATALOG_POLYSELECT_TURNOFF"));
                Imports.Extern_PrintRed();
                return;
            }

            globalTree.SelectedNode = e.Node;
        }

        private void buttonTreeSort_Click(object sender, EventArgs e)
        {
            if (Imports.Extern_IsWorldLoaded() == 0)
            {
                return;
            }

            var sw = Stopwatch.StartNew();

            //globalTree.Sort();
            Helper.SortWholeTree(globalTree);
            sw.Stop();

            //MessageBox.Show($"Sort() done in {sw.ElapsedMilliseconds} ms");
        }

        private void globalTree_BeforeSelect(object sender, TreeViewCancelEventArgs e)
        {
            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_VOBCATALOG_POLYSELECT_TURNOFF"));
                Imports.Extern_PrintRed();
                e.Cancel = true;
                return;
            }

            previousSelectedNode = globalTree.SelectedNode;
        }

        private void ObjTree_Load(object sender, EventArgs e)
        {
            if (Properties.Settings.Default.TreeWinLocation != null)
            {
                this.Location = Properties.Settings.Default.TreeWinLocation;
            }

            

        }

        private void ObjTree_Shown(object sender, EventArgs e)
        {
        }

        private void ObjTree_KeyPress(object sender, KeyPressEventArgs e)
        {
           // e.Handled = true;
        }

        private void globalTree_KeyPress(object sender, KeyPressEventArgs e)
        {
            e.Handled = true;
        }

        private void globalTree_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Apps || (e.Shift && e.KeyCode == Keys.F10))
            {
                TryGetVobNode(globalTree.SelectedNode, out contextMenuParentVob);
            }
        }

        private void сделатьРодителемДляНовыхВобовToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            uint vob = 0;


            uint.TryParse(tag, out vob);



            int canBeParent = Imports.Extern_CanBeGlobalParent(vob);


            if (canBeParent == 0)
            {
                MessageBox.Show(Localizator.Get("QUICKVOBS_CANTBE_PARENT"));
                return;
            }



            var globalEntry = quickVobMan.GetGlobalParentNode();


            if (globalEntry != null )
            {
                if (globalEntry.quickNode != null)
                {
                    quickTree.Nodes.Remove(globalEntry.quickNode);
                }

                globalEntry.Clean();
            }
            else
            {
                globalEntry = quickVobMan.Add();
                globalEntry.isParent = true;
            }

            

            TreeNodeCollection nodes = SpacerNET.objTreeWin.quickTree.Nodes;

            int classNameFoundPos = -1;

            classNameFoundPos = CreateAndGetFolderQuickTree(Localizator.Get("QUICKVOBS_PARENT"));

            TreeNode newNode = nodes[classNameFoundPos].Nodes.Add(node.Name);
            newNode.Tag = node.Tag;
            newNode.ImageIndex = 1;
            newNode.SelectedImageIndex = 1;
            newNode.Text = node.Text;

            globalEntry.quickNode = newNode;
            globalEntry.realNode = node;

            Utils.PrintLogInfo("[~]: ", Localizator.Get("WIN_INFO_SHOW_ACTION_SET_GLOBAL_PARENT"), Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkViolet);


            Imports.Extern_MakeGlobalParent(vob);
        }

        private void очиститьРодителяДляВобовToolStripMenuItem_Click(object sender, EventArgs e)
        {

            var globalEntry = quickVobMan.GetGlobalParentNode();

            if (globalEntry != null && globalEntry.quickNode != null)
            {
                quickTree.Nodes.Remove(globalEntry.quickNode);
                globalEntry.Clean();

                Utils.AddInfoUserAction("[~]: " + Localizator.Get("WIN_INFO_SHOW_ACTION_NULL_GLOBAL_PARENT")
               + ".", Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkViolet);
            }

            Imports.Extern_CleanGlobalParent();
        }

        private void makeParentOfSelectedVobsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (contextMenuParentVob == 0) return;

            int moved = Imports.Extern_ReparentSelectedVobs(contextMenuParentVob);
            if (moved == 0) return;

            TreeEntry parentEntry;
            if (globalEntries.TryGetValue(contextMenuParentVob, out parentEntry) && parentEntry.node != null)
            {
                parentEntry.node.Expand();
                parentEntry.node.EnsureVisible();
            }

            Utils.AddInfoUserAction("[~]: " + Localizator.Get("CONTEXTMENU_TREE_PARENT_SELECTED")
                + " (" + moved + ").", Theme.IsDark ? Color.FromArgb(255, 255, 255, 0) : Color.DarkViolet);
        }

        private void contextMenuStripTree_Opening(object sender, CancelEventArgs e)
        {
            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_VOBCATALOG_POLYSELECT_TURNOFF"));
                Imports.Extern_PrintRed();
                e.Cancel = true;
                return;
            }

            bool multiSelection = SpacerNET.form.IsMultiSelectionMode;
            makeParentOfSelectedVobsToolStripMenuItem.Visible = multiSelection;
            makeParentOfSelectedVobsToolStripMenuItem.Enabled = multiSelection
                && contextMenuParentVob != 0
                && globalEntries.ContainsKey(contextMenuParentVob)
                && Imports.Extern_GetMultiSelectionCount() > 0;
        }

        private void quickTree_BeforeCollapse(object sender, TreeViewCancelEventArgs e)
        {
            e.Cancel = true;
        }

        private void tabControl1_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (tabControlObjectList.SelectedIndex == 1)
            {
                quickTree.ExpandAll();
            }

        }

        private void quickTree_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            TreeNode node = quickTree.SelectedNode;

            if (node == null) return;

            string tag = node.Tag.ToString();


            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            tabControlObjectList.SelectedIndex = 0;

            var globalEntry = quickVobMan.GetEntryByQuickNode(node);


            if (globalEntry != null)
            {
                globalTree.SelectedNode = globalEntry.realNode;
            }
           

            uint addr = Convert.ToUInt32(node.Tag);

            ConsoleEx.WriteLineGreen("OnSelectDoubleClick quickNode: vob " + Utils.ToHex(addr));

            Imports.Extern_SelectVob(addr);
            SpacerNET.form.Focus();
        }


        void AddVobInQuickList(TreeNode node, uint vob)
        {
            if (!quickVobMan.AlreadyInList(vob))
            {
                var entry = quickVobMan.Add();

                TreeNodeCollection nodes = SpacerNET.objTreeWin.quickTree.Nodes;

                int classNameFoundPos = -1;

                classNameFoundPos = CreateAndGetFolderQuickTree(Localizator.Get("QUICKVOBS_ACCESS"));

                TreeNode newNode = nodes[classNameFoundPos].Nodes.Add(node.Name);
                newNode.Tag = node.Tag;
                newNode.ImageIndex = 1;
                newNode.SelectedImageIndex = 1;
                newNode.Text = node.Text;

                entry.quickNode = newNode;
                entry.realNode = node;
            }
        }

        private void AddQuickVobToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            uint vob = 0;

            uint.TryParse(tag, out vob);

            AddVobInQuickList(node, vob);


        }

        private void toolStripClearGlobalPar_Click(object sender, EventArgs e)
        {
            var globalEntry = quickVobMan.GetGlobalParentNode();

            if (globalEntry != null && globalEntry.quickNode != null)
            {
                quickTree.Nodes.Remove(globalEntry.quickNode);
                globalEntry.Clean();

            }

            Imports.Extern_CleanGlobalParent();
        }

        private void toolStripMenuRemoveQuickVob_Click(object sender, EventArgs e)
        {
            TreeNode node = quickTree.SelectedNode;

            if (node == null) return;

            string tag = node.Tag.ToString();


            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            quickVobMan.RemoveByQuickNode(node);
            quickTree.Nodes.Remove(node);
        }

        private void quickTree_MouseClick(object sender, MouseEventArgs e)
        {
            
            
        }

        private void quickTree_MouseDown(object sender, MouseEventArgs e)
        {
            TreeNode node = quickTree.GetNodeAt(e.Location);

            if (node == null)
            {
                return;
            }

            string tag = node.Tag.ToString();


            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            uint addr = Convert.ToUInt32(node.Tag);

            ConsoleEx.WriteLineGreen("FastAccess select node: vob " + Utils.ToHex(addr));


            Imports.Extern_SelectVobSync(addr);

            SpacerNET.form.Focus();
        }

        private void toolStripMenuRestorePos_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            uint vob = 0;

            uint.TryParse(tag, out vob);


            ConsoleEx.WriteLineGreen("RestorePos: vob " + Utils.ToHex(vob));

            Imports.Extern_RestorePosition(vob);
            SpacerNET.form.Focus();

        }

        [DllExport]
        public static void OnRemoveGlobalParent()
        {
            var globalEntry = quickVobMan.GetGlobalParentNode();

            if (globalEntry != null && globalEntry.quickNode != null)
            {
                SpacerNET.objTreeWin.quickTree.Nodes.Remove(globalEntry.quickNode);
                globalEntry.Clean();

            }
        }


        //================================================================

            /*
        public static int CreateAndGetFolderMat(string className)
        {

            TreeNodeCollection nodes = SpacerNET.objTreeWin.matTree.Nodes;

            int classNameFoundPos = -1;

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Text == className)
                {
                    classNameFoundPos = i;
                    break;
                }
            }

            if (classNameFoundPos == -1)
            {

                TreeNode newNode = nodes.Add(className);
                newNode.Tag = Constants.TAG_FOLDER;
                newNode.ImageIndex = 0;
                newNode.SelectedImageIndex = 0;

                classNameFoundPos = newNode.Index;
            }

            return classNameFoundPos;
        }

    */


       

        

        private void matTree_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            /*
            TreeNode node = matTree.SelectedNode;

            if (node == null) return;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            uint addr = Convert.ToUInt32(node.Tag);

            ConsoleEx.WriteLineGreen("OnSelectDoubleClick node: material " + Utils.ToHex(addr));

            Imports.Extern_SelectMat(addr);
            SpacerNET.form.Focus();
            */
        }

        private void buttonSortMatTree_Click(object sender, EventArgs e)
        {
           // matTree.Sort();
        }

        private void buttonCollapseMatTree_Click(object sender, EventArgs e)
        {
           // matTree.CollapseAll();
        }

        private void buttonExpandMatTree_Click(object sender, EventArgs e)
        {
           // matTree.ExpandAll();
        }

        private void matTree_MouseClick(object sender, MouseEventArgs e)
        {
            //matTree_MouseDoubleClick(null, e);
        }

        private void tempInvisibleToolStrip_Click(object sender, EventArgs e)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }

            uint vob = 0;

            uint.TryParse(tag, out vob);

            Imports.Extern_RemoveAsParent(vob);
        }

        private void comboBoxFilterVobsSelect_SelectedIndexChanged(object sender, EventArgs e)
        {
            ComboBox ch = sender as ComboBox;

            int index = ch.SelectedIndex;

            Imports.Extern_SetVobPickFilter(index);
        }



        [DllExport]
        public static void AddVobToFastList()
        {
            var globalTree = SpacerNET.objTreeWin.globalTree;

            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            uint vob = Imports.Stack_PeekUInt();

            uint.TryParse(tag, out vob);

            if (vob == 0)
            {
                return;
            }

            SpacerNET.objTreeWin.AddVobInQuickList(node, vob);
        }

        private void globalTree_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                TryGetVobNode(globalTree.GetNodeAt(e.Location), out contextMenuParentVob);
            }

            if (SpacerNET.form.toolStripButtonMaterial.Checked)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_VOBCATALOG_POLYSELECT_TURNOFF"));
                Imports.Extern_PrintRed();
                return;
            }


            switch (e.Button)
            {
                case MouseButtons.Middle:
                {

                        TreeNode node = globalTree.GetNodeAt(e.Location);

                        if (node != null)
                        {
                            // fix proper name for selected node
                            string text = node.Text;

                            if (text.Length == 0 || !text.Contains('('))
                            {
                                return;
                            }

                            int index = text.LastIndexOf('(');

                            text = text.Substring(0, index - 1);
                            text = text.Trim();

                            Utils.SetCopyText(text);
                        }
                        
                }
                    
                break;
            }
        }

        public void SaveVisualDialog(bool includeChildren)
        {
            if (globalTree.SelectedNode == null)
            {
                return;
            }

            TreeNode node = globalTree.SelectedNode;

            string tag = node.Tag.ToString();

            if (tag.Length == 0 || tag == Constants.TAG_FOLDER)
            {
                return;
            }


            uint vob = 0;


            uint.TryParse(tag, out vob);

            if (vob == 0)
            {
                return;
            }


            saveFileDialogVobTree.Filter = Constants.FILE_FILTER_SAVE_ONLY_MESH;

            Imports.Stack_PushString("savedVobsVisualPath");
            Imports.Extern_GetSettingStr();
            string path = Imports.Stack_PeekString();

            string fileName = SpacerNET.objTreeWin.globalTree.SelectedNode.Text;

            fileName = fileName.Replace(" (zCVob)", "");
            fileName = fileName.Replace(".3DS", "");

            if (fileName.Length == 0)
            {
                fileName = "VOBNAME";
            }

            if (path.Length == 0)
            {

                path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "..\\_work\\data\\meshes\\"));

                ConsoleEx.WriteLineRed(path);
            }


            saveFileDialogVobTree.InitialDirectory = Utils.GetInitialDirectory(path);


            saveFileDialogVobTree.RestoreDirectory = true;
            saveFileDialogVobTree.FileName = fileName + ".MSH";

            //Imports.Extern_BlockMouse(true);

            if (saveFileDialogVobTree.ShowDialog(this) == DialogResult.OK)
            {
                string pathSave = Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(saveFileDialogVobTree.FileName)));

                string selectedPath = Utils.FixPath(Path.GetFullPath(saveFileDialogVobTree.FileName));
                string appDirectory = Utils.FixPath(Path.GetDirectoryName(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath)))) + Constants.FILE_PATH_SAVE_VOB_MESH;

                Console.WriteLine(selectedPath);
                Console.WriteLine(appDirectory);

                if (!selectedPath.StartsWith(appDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(Localizator.Get("MSG_COMMON_FILE_PATH_SAVE_VOB_MESH"));
                    return;
                }
 


                Imports.Stack_PushString(pathSave);
                Imports.Stack_PushString("savedVobsVisualPath");
                Imports.Extern_SetSettingStr();




                FileInfo fi = new FileInfo(saveFileDialogVobTree.FileName);
                string filePath = fi.Name;

                Imports.Stack_PushString(filePath);

                Imports.Extern_SaveVobsVisualToFile(vob, includeChildren);
            }
        }
        private void allChildrenVobsToolStripMenuItem_Click(object sender, EventArgs e)
        {

            SaveVisualDialog(true);


        }

        private void onlyParentVobToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SaveVisualDialog(false);
        }

        private void globalTree_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            
        }

        private void createCONTEXTMENUTREECREATECAMERASTARTPOSVobToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (Imports.Extern_IsWorldLoaded() == 0)
            {
                return;
            }

            Imports.Extern_CreateVobSpacerCameraStartPos();

            SpacerNET.form.Focus();
        }
    }

    internal sealed class GroupSelectionTreeView : TreeView
    {
        internal Func<Point, Keys, bool, bool> GroupClick;
        internal bool GroupMode { get; private set; }
        private HashSet<uint> groupSelection = new HashSet<uint>();

        internal void SetGroupSelection(bool active, HashSet<uint> selected)
        {
            bool changed = GroupMode != active || !groupSelection.SetEquals(selected);
            GroupMode = active;
            groupSelection = selected;
            DrawMode = active ? TreeViewDrawMode.OwnerDrawText : TreeViewDrawMode.Normal;
            if (changed) Invalidate();
        }

        internal bool IsGroupSelected(TreeNode node)
        {
            uint address;
            return GroupMode && node != null && node.Tag != null
                && uint.TryParse(node.Tag.ToString(), out address) && groupSelection.Contains(address);
        }

        protected override void OnDrawNode(DrawTreeNodeEventArgs e)
        {
            if (!GroupMode) { e.DrawDefault = true; return; }
            bool selected = IsGroupSelected(e.Node);
            Color back = selected ? (Theme.IsDark ? Theme.Accent : SystemColors.Highlight)
                : e.Node.BackColor.IsEmpty ? BackColor : e.Node.BackColor;
            Color fore = selected ? (Theme.IsDark ? Theme.FgPrimary : SystemColors.HighlightText)
                : e.Node.ForeColor.IsEmpty ? ForeColor : e.Node.ForeColor;
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Node.Text, e.Node.NodeFont ?? Font,
                e.Bounds, fore, back, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
                | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            if (Focused && e.Node == SelectedNode)
                ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, fore, back);
        }

        protected override void WndProc(ref Message message)
        {
            const int leftDown = 0x0201, leftDoubleClick = 0x0203;
            // Run before native selection, drag/drop and single-object callbacks.
            if ((message.Msg == leftDown || message.Msg == leftDoubleClick) && GroupClick != null)
            {
                int position = message.LParam.ToInt32();
                var point = new Point((short)(position & 0xffff), (short)(position >> 16));
                Keys modifiers = ModifierKeys & Keys.Alt;
                int buttons = message.WParam.ToInt32();
                if ((buttons & 0x0008) != 0) modifiers |= Keys.Control;
                if ((buttons & 0x0004) != 0) modifiers |= Keys.Shift;
                if (GroupClick(point, modifiers, message.Msg == leftDoubleClick))
                {
                    Focus();
                    message.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref message);
        }
    }
}
