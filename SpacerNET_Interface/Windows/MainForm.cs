
using SpacerUnion.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SpacerUnion
{

   
    public partial class MainForm : Form
    {
        

        public Form renderTarget = null;
        public string currentWorldName = "";
        public bool meshOpenFirst = false;
        public string locationName;

        public Font mainUIFont = null;
        public float scaleIconsSize = 1.0f;

        private System.Windows.Forms.Timer timerStatusBar;

        internal bool IsMultiSelectionMode
        {
            get { return toolStripButtonMulti.Checked; }
        }


        private GroupSelectionForm multiSelectionWindow;
        private System.Windows.Forms.Timer multiSelectionTimer;
        private bool groupWindowActive;

        private void InitializeMultiSelectionWindow()
        {
            multiSelectionWindow=new GroupSelectionForm(this);
            if(SpacerNET.windowsList!=null)SpacerNET.windowsList.Add(multiSelectionWindow);
            ThemeApplier.RegisterDialog(multiSelectionWindow);
            multiSelectionTimer=new System.Windows.Forms.Timer {Interval=200};
            multiSelectionTimer.Tick+=(s,e)=>RefreshMultiSelectionWindow();
            multiSelectionTimer.Start();
            FormClosed+=(s,e)=> {
                multiSelectionTimer.Stop();multiSelectionTimer.Dispose();multiSelectionWindow.Dispose();
            };
        }

        /// <summary>Leave group mode while retaining the reusable tool window and restoring tree drawing.</summary>
        internal void LeaveGroupSelection()
        {
            toolStripButtonMulti.Checked=false;
            Imports.Stack_PushString("bToggleWorkMode");
            Imports.Extern_SetSetting(0);
            multiSelectionWindow.Hide();
            groupWindowActive=false;
            if(SpacerNET.objTreeWin!=null)SpacerNET.objTreeWin.RefreshMultiSelection(false);
        }

        /// <summary>Native callback: 1 blocks group viewport input over UI/fields, 0 permits it.</summary>
        [DllExport]
        public static int IsMultiSelectionInputBlocked()
        {
            var form=SpacerNET.form;
            if(form==null||form.IsDisposed||form.renderTarget==null)return 1;
            if(form.multiSelectionWindow!=null&&form.multiSelectionWindow.ContainsFocus)return 1;
            if(!IsMouseOverControl(form.renderTarget))return 1;
            return IsSceneClickBlocked();
        }

        /// <summary>Synchronize the group controls and Objects tree without repeatedly taking focus.</summary>
        internal void RefreshMultiSelectionWindow()
        {
            if(multiSelectionWindow==null||IsDisposed)return;
            bool active=IsMultiSelectionMode&&!string.IsNullOrEmpty(currentWorldName);
            if(SpacerNET.objTreeWin!=null&&!SpacerNET.objTreeWin.IsDisposed)
                SpacerNET.objTreeWin.RefreshMultiSelection(active);
            if(!active) {
                multiSelectionWindow.Hide();groupWindowActive=false;return;
            }
            multiSelectionWindow.RefreshState();
            // Show once per activation. Do not fight HideWindows or steal focus every timer tick.
            if(!groupWindowActive&&Visible) {
                multiSelectionWindow.Show(this);groupWindowActive=true;
            }
        }

        public enum ToggleMenuType
        {
            ToggleVobs = 0,
            ToggleWaynet,
            ToggleHelpers,
            ToggleBbox,
            ToggleInvis
        }

       
        public MainForm()
        {
            InitializeComponent();
            this.KeyPreview = true;
            InitializeMultiSelectionWindow();


            UpdateSpacerCaption("");

            timerStatusBar = new System.Windows.Forms.Timer { Interval = 1000 };
            timerStatusBar.Tick += TimerStatusBar_Tick;
            timerStatusBar.Start();
        }

        private void TimerStatusBar_Tick(object sender, EventArgs e)
        {
            if (!statusStripBottom.Visible) return;

            string world = string.IsNullOrEmpty(currentWorldName) ? "—" : currentWorldName;
            int polys = 0;
            if (!string.IsNullOrEmpty(currentWorldName))
            {
                polys = Imports.Extern_GetPolysCount();
            }
            long ramMb = Process.GetCurrentProcess().WorkingSet64 / (1024L * 1024L);

            lblStatusWorld.Text = Localizator.Get("STATUS_WORLD") + " " + world;
            lblStatusTris.Text = Localizator.Get("STATUS_TRIS") + " " + polys.ToString("N0");
            lblStatusRam.Text = Localizator.Get("STATUS_RAM") + " " + ramMb + " MB";
        }

        public void ApplyStatusBarVisibility(bool visible)
        {
            statusStripBottom.Visible = visible;
        }


        public bool IsWorldCanBeCompiled()
        {
            bool result = false;

            if (Imports.Extern_GetOption_CanCompileWorldAgain() == 1)
            {
                result = true;
            }
            else
            {
                result = Imports.Extern_IsWorldCompiled() == 1 ? false : true;
            }

            return result;
        }


        [DllExport]
        public static void GetSpacerVersion()
        {
            Imports.Stack_PushString(Constants.SPACER_VERSION);

        }

        
        

        public void UpdateSpacerCaption(string title)
        {
            currentWorldName = title;
            this.Text = "Spacer.NET (" + Constants.SPACER_VERSION + ") " + title;

            locationName = title;
        }

        public void OnClosingSpacer()
        {
            //ConsoleEx.WriteLineYellow("OnClosingSpacer");
            SpacerNET.macrosWin.macros.OnUpdateAndSave();
            SpacerNET.matFilterWin.OnClose();
            SpacerNET.objectsWin.OnClose();
            SpacerNET.vobCatForm.SaveToFile();
            SpacerNET.objectsWin.SaveSpawnFile();
        }
        
        private void CloseApp()
        {
           

            Imports.Stack_PushString("askExitZen");


            if (currentWorldName != "" && Imports.Extern_GetSetting() == 1)
            {
                DialogResult res = MessageBox.Show(Localizator.Get("askSure"), Localizator.Get("confirmation"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);


                if (res == DialogResult.OK)
                {
                    OnClosingSpacer();
                    SpacerNET.CloseApplication();
                }
            }
            else
            {
                OnClosingSpacer();
                SpacerNET.CloseApplication();
            }
        }
        private void выходToolStripMenuItem_Click(object sender, EventArgs e)
        {
            CloseApp();
        }

        public void ResetInterface()
        {
            ObjTree.globalEntries.Clear();
            SpacerNET.objTreeWin.globalTree.Nodes.Clear();
            //SpacerNET.objTreeWin.matTree.Nodes.Clear();
            SpacerNET.objTreeWin.quickTree.Nodes.Clear();
            SpacerNET.objectsWin.BlockInterfaceWhileCameraMoving(false);
            SpacerNET.objectsWin.Reset();

            SpacerNET.vobList.ClearListBox();
            ObjectsWindow.CleanProps();
            toolStripMenuItemMerge.Enabled = false;
            saveZenToolStripMenuItem.Enabled = false;
            saveUncZenToolStrip.Enabled = false;
            toolStripMenuExtractMesh.Enabled = false;
            compileLightToolStrip.Enabled = false;
            compileWorldToolStrip.Enabled = false;
            analyseWaynetToolStripMenuItem.Enabled = false;
            playHeroToolStrip.Enabled = false;
            rainToolStripMenuItem.Enabled = false;
            cameraCoordsToolStrip.Enabled = false;
            dayTimeToolStrip.Enabled = false;
            toolStripMenuResetWorld.Enabled = false;
            toolStripMenuItemMergeMesh.Enabled = false;
            stripSpecialFunctions.Enabled = false;
            SpacerNET.pfxWin.ToggleInterface(false);
            SpacerNET.errorForm.ToggleInterface(false);
            SpacerNET.vobCatForm.ToggleInterface(false);
            SpacerNET.uvForm.ToggleInterface(false);
            // UnionNET.partWin.listBoxParticles.Items.Clear();
            // UnionNET.partWin.listBoxItems.Items.Clear();
        }

        // applied after the language has been loaded
        public void UpdateLangAfter()
        {
            //ConsoleEx.WriteLineRed("Main:UpdateLangAfter");

            SpacerNET.objectsWin.SetHintWPFP();

        }
        public void UpdateLang()
        {
            multiSelectionWindow.UpdateLanguage();
            ToolStripMenuFile.Text = Localizator.Get("MENU_TOP_FILE");
            toolStripMenuResetWorld.Text = Localizator.Get("MENU_TOP_RESET");
            exitToolStripMenuItem.Text = Localizator.Get("MENU_TOP_EXIT");
            languageToolStripMenuItem.Text = Localizator.Get("MENU_TOP_LANG");


            toolStripMenuHelp.Text = Localizator.Get("MENU_TOP_HELP");
            toolStripMenuItemSettings.Text = Localizator.Get("MENU_TOP_SETTINGS");
            mainToolStripMenuItem.Text = Localizator.Get("MENU_TOP_SETTINGS_MAIN");
            ToolStripMenuWorld.Text = Localizator.Get("MENU_TOP_WORLD");
            ToolStripMenuView.Text = Localizator.Get("MENU_TOP_VIEW");

            openZENToolStripMenuItem.Text = Localizator.Get("MENU_TOP_OPENZEN");
            toolStripMenuOpenMESH.Text = Localizator.Get("MENU_TOP_MESH");
            toolStripMenuItemMerge.Text = Localizator.Get("MENU_TOP_MERGE");
            toolStripMenuItemMergeMesh.Text = Localizator.Get("MENU_TOP_MERGEMESH");
            saveZenToolStripMenuItem.Text = Localizator.Get("MENU_TOP_SAVEZEN");
            saveUncZenToolStrip.Text = Localizator.Get("MENU_TOP_SAVEZENUNC");
            toolStripMenuExtractMesh.Text = Localizator.Get("MENU_TOP_SAVEMESH");
            aboutToolStripMenuItem.Text = Localizator.Get("MENU_TOP_ABOUT");


            showToolStripMenuItem.Text = Localizator.Get("MENU_TOP_VIEW_SHOW");

            WinPosMenu.Text = Localizator.Get("MENU_TOP_WIN_POS");
            resetWinAction.Text = Localizator.Get("MENU_TOP_WIN_POS_RESET");
            preset1ToolStripMenuItem.Text = Localizator.Get("MENU_TOP_WIN_POS_PRESET_1");
            preset2ToolStripMenuItem.Text = Localizator.Get("MENU_TOP_WIN_POS_PRESET_2");

            changeFontToolStripMenuItem.Text = Localizator.Get("changeFontToolStripMenuItem");
            setFontUIToolStripMenuItem.Text = Localizator.Get("setFontUIToolStripMenuItem");
            resetDefaultToolStripMenuItem.Text = Localizator.Get("resetDefaultToolStripMenuItem");

            changeIconsScaleToolStripMenuItem.Text = Localizator.Get("TOP_MENU_CHANGE_ICONS_SCALE");
            setDefault10ToolStripMenuItem.Text = Localizator.Get("TOP_MENU_CHANGE_ICONS_DEFAULT");


            toolStripMenuItem5.Text = Localizator.Get("MENU_TOP_VIEW_VOBS");
            toolStripMenuItem6.Text = Localizator.Get("MENU_TOP_VIEW_WAYNET");
            toolStripMenuItem7.Text = Localizator.Get("MENU_TOP_VIEW_HELPER");


            compileLightToolStrip.Text = Localizator.Get("MENU_TOP_COMPILE_LIGHT");
            compileWorldToolStrip.Text = Localizator.Get("MENU_TOP_COMPILE_WORLD");
            cameraCoordsToolStrip.Text = Localizator.Get("MENU_TOP_CAM");
            прыгнутьНа000КоординатыToolStripMenuItem.Text = Localizator.Get("MENU_TOP_CAM_ZERO");
            ввестиКоординатыToolStripMenuItem.Text = Localizator.Get("MENU_TOP_CAM_COORDS");
            dayTimeToolStrip.Text = Localizator.Get("MENU_TOP_DAYTIME");
            ToolStripMenuTimeMorning.Text = Localizator.Get("MENU_TOP_MORN");
            ToolStripMenuTimeDay.Text = Localizator.Get("MENU_TOP_NOON");
            ToolStripMenuTimeEvening.Text = Localizator.Get("MENU_TOP_AFTERNOON");
            ToolStripMenuTimeNight.Text = Localizator.Get("MENU_TOP_NIGHT");
            analyseWaynetToolStripMenuItem.Text = Localizator.Get("MENU_TOP_ANALYSE_WAYNET");
            playHeroToolStrip.Text = Localizator.Get("MENU_TOP_PLAY_THE_GAME");

            stripSpecialFunctions.Text = Localizator.Get("MENU_TOP_SPECIAL_FUNCS");
            stripSpecialFormVobsVisuals.Text = Localizator.Get("MENU_TOP_CREATE_VOB_VISUALS_LIST");

            keyBindsToolStripMenuItem.Text = Localizator.Get("MENU_TOP_KEYSBINDS");


            toolStripButtonInfo.Text = Localizator.Get("MENU_TOP_HOVER_WININFO");
            toolStripButtonBig.Text = Localizator.Get("MENU_TOP_HOVER_WINOBJ");
            toolStripButtonSound.Text = Localizator.Get("MENU_TOP_HOVER_WINSOUND");
            toolStripButtonTree.Text = Localizator.Get("MENU_TOP_HOVER_WINTREE");
            toolStripButtonProps.Text = Localizator.Get("MENU_TOP_HOVER_WINPROPS");
            toolStripButtonVobCont.Text = Localizator.Get("MENU_TOP_HOVER_WINVOBLIST");

            toolStripButtonVobs.Text = Localizator.Get("MENU_TOP_VIEW_VOBS");
            toolStripButtonWaynet.Text = Localizator.Get("MENU_TOP_VIEW_WAYNET");
            toolStripButtonHelpVobs.Text = Localizator.Get("MENU_TOP_VIEW_HELPER");
            
            toolStripButtonBBox.Text = Localizator.Get("MENU_TOP_VIEW_BBOX");
            toolStripButtonInvisible.Text = Localizator.Get("MENU_TOP_VIEW_INVIS");
            toolStripButtonGratt.Text = Localizator.Get("MENU_TOP_VIEW_ALTCONTROLLER");
            toolStripButtonMaterial.Text = Localizator.Get("MENU_TOP_VIEW_POLYGON");
            toolStripButtonGrass.Text = Localizator.Get("MENU_TOP_VIEW_GRASS");
            toolStripButtonMulti.Text = Localizator.Get("MENU_TOP_VIEW_MULTI");

            toolStripButtonMacros.Text = Localizator.Get("WIN_MACROSES");
            toolStripButtonFilter.Text = Localizator.Get("WIN_MATFILTER_FILTER_TITLE");
            toolStripVobVisualInfo.Text = Localizator.Get("WIN_TOOLTIP_VISUAL_INFO");

            toolStripButtonNoGrass.Text = Localizator.Get("WIN_TOOLTIP_NOGRASS");
            toolStripButtonPfxEditor.Text = Localizator.Get("PFX_EDITOR_TITLE");
            toolStripButtonErrorReport.Text = Localizator.Get("ERROR_REPORT_TITLE");
            toolStripButtonCatalog.Text = Localizator.Get("WIN_VOBCATALOG_TITLE");

            freezeTimeToolStripMenuItem.Text = Localizator.Get("MENU_TOP_VIEW_FREEZETIME");

            renderModeToolStripMenuItem.Text = Localizator.Get("MENU_TOP_VIEW_RENDERMODE");


            toolStripButtonMaterial.ToolTipText = toolStripButtonMaterial.Text;
            toolStripButtonGrass.ToolTipText = toolStripButtonGrass.Text;
            toolStripButtonGratt.ToolTipText = toolStripButtonGratt.Text;
            toolStripButtonMulti.ToolTipText = toolStripButtonMulti.Text;
            toolStripButtonCatalog.ToolTipText = toolStripButtonCatalog.Text;
            toolStripButtonErrorReport.ToolTipText = toolStripButtonErrorReport.Text;


            rainToolStripMenuItem.Text = Localizator.Get("MENU_TOP_RAIN_COMMON");
            stopRainToolStripMenuItem.Text = Localizator.Get("MENU_TOP_RAIN_STOP");
            startRainsmoothlyToolStripMenuItem.Text = Localizator.Get("MENU_TOP_RAIN_START_SMOOTHLY");
            startRainfullyToolStripMenuItem.Text = Localizator.Get("MENU_TOP_RAIN_START_FULLY");

            if (SpacerNET.isInit)
            {
                this.UpdateLangAfter();
            }

            
        }



        private void MainForm_Load(object sender, EventArgs e)
        {

            renderTarget = new Form();
            renderTarget.TopLevel = false;
            panelMain.Controls.Add(renderTarget);
            renderTarget.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            renderTarget.Dock = DockStyle.Fill;
            renderTarget.Show();

            //toolStripTop.BringToFront();
        }

        public void MainMenuInterfaceToggle(bool mode)
        {
            menuStripTopMain.Enabled = mode;
            toolStripTop.Enabled = mode;
        }


        [DllExport]
        public static void ToggleMainMenuInterface(int mode)
        {
            SpacerNET.form.MainMenuInterfaceToggle(Convert.ToBoolean(mode));
        }
        


         [DllExport]
        public static void LoadZenAuto()
        {
            string path = Imports.Stack_PeekString();
            string fileName = Path.GetFileName(path);

            //ConsoleEx.WriteLineGreen(path);

            if (!File.Exists(path))
            {
                return;
            }



            Stopwatch s = new Stopwatch();
            s.Start();


            Imports.Stack_PushString("fullPathTitle");

            if (Imports.Extern_GetSetting() != 0)
            {
                SpacerNET.form.UpdateSpacerCaption(path);
            }
            else
            {
                SpacerNET.form.UpdateSpacerCaption(fileName);
            }

           
            SpacerNET.form.ResetInterface();

            SpacerNET.form.AddText(fileName + " " + Localizator.Get("isLoading"), Color.FromArgb(255, 255, 0, 0));
            ConsoleEx.WriteLineGreen(fileName + " " + Localizator.Get("isLoading"));

            SpacerNET.form.currentWorldName = fileName;

            Imports.Stack_PushString(path);
            Imports.Extern_LoadWorld();

            s.Stop();


            Utils.PrintTimeInfo("loadZenTime", s.Elapsed.Ticks);

            SpacerNET.form.toolStripMenuItemMerge.Enabled = false;
            SpacerNET.form.saveZenToolStripMenuItem.Enabled = true;
            SpacerNET.form.saveUncZenToolStrip.Enabled = true;
            SpacerNET.form.toolStripMenuExtractMesh.Enabled = true;
            

            SpacerNET.form.analyseWaynetToolStripMenuItem.Enabled = true;
            SpacerNET.form.playHeroToolStrip.Enabled = true;
            SpacerNET.form.rainToolStripMenuItem.Enabled = true;
            SpacerNET.form.stripSpecialFunctions.Enabled = true;
            SpacerNET.form.cameraCoordsToolStrip.Enabled = true;
            SpacerNET.form.dayTimeToolStrip.Enabled = true;
            SpacerNET.form.toolStripMenuResetWorld.Enabled = true;
            SpacerNET.form.compileWorldToolStrip.Enabled = SpacerNET.form.IsWorldCanBeCompiled();
            SpacerNET.form.compileLightToolStrip.Enabled = true;
        }




        private void openZENToolStripMenuItem_Click(object sender, EventArgs e)
        {
            openFileDialog.Filter = Constants.FILE_FILTER_OPEN_ZEN;

            Imports.Stack_PushString("zenzPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            //ConsoleEx.WriteLineRed(path);


            openFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);


            openFileDialog.RestoreDirectory = true;
            openFileDialog.FileName = String.Empty;

            if (openFileDialog.ShowDialog(this) == DialogResult.OK)
            {
                string filePath = openFileDialog.FileName;

                if (!Utils.IsPathWorkFolder(filePath))
                {
                    MessageBox.Show(Localizator.Get("WORK_PATH_ERROR"));
                    return;
                }

                if (filePath.ToUpper().Contains(".3DS"))
                {
                    MessageBox.Show(Localizator.Get("ZEN_BAD_NAME"));
                    return;
                }


                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialog.FileName))));
                Imports.Stack_PushString("zenzPath");
                Imports.Extern_SetSettingStr();


                Imports.Stack_PushString(Utils.FixPath(openFileDialog.FileName));
                Imports.Stack_PushString("openLastZenPath");
                Imports.Extern_SetSettingStr();

               


                Imports.Stack_PushString("fullPathTitle");

                if (Imports.Extern_GetSetting() != 0)
                {
                    UpdateSpacerCaption(filePath);
                }
                else
                {
                    UpdateSpacerCaption(openFileDialog.SafeFileName);
                }
               

                Stopwatch s = new Stopwatch();
                s.Start();

                ResetInterface();

                SpacerNET.form.AddText(openFileDialog.SafeFileName + " " + Localizator.Get("isLoading"), Color.FromArgb(255, 255, 0, 0));
                ConsoleEx.WriteLineGreen(openFileDialog.SafeFileName + " " + Localizator.Get("isLoading"));

                currentWorldName = openFileDialog.SafeFileName;

                Imports.Stack_PushInt(openFileDialog.FilterIndex);
                Imports.Stack_PushString(filePath);

                MainMenuInterfaceToggle(false);
                Imports.Extern_LoadWorld();
                MainMenuInterfaceToggle(true);
                s.Stop();


                Utils.PrintTimeInfo("loadZenTime", s.Elapsed.Ticks);


                toolStripMenuItemMerge.Enabled = false;

                /*
                if (!Imports.Extern_IsWorldCompiled())
                {
                    SpacerNET.form.toolStripMenuItemMerge.Enabled = true;
                    SpacerNET.form.compileWorldToolStrip.Enabled = true;
                    SpacerNET.form.dayTimeToolStrip.Enabled = true;
                    SpacerNET.form.toolStripMenuResetWorld.Enabled = true;
                }
                else
                {
                    SpacerNET.form.compileLightToolStrip.Enabled = true;
                    SpacerNET.form.saveZenToolStripMenuItem.Enabled = true;
                    SpacerNET.form.analyseWaynetToolStripMenuItem.Enabled = true;
                    SpacerNET.form.playHeroToolStrip.Enabled = true;
                    SpacerNET.form.cameraCoordsToolStrip.Enabled = true;
                    SpacerNET.form.dayTimeToolStrip.Enabled = true;
                    SpacerNET.form.toolStripMenuResetWorld.Enabled = true;
                }
                */

                SpacerNET.form.compileLightToolStrip.Enabled = true;
                SpacerNET.form.saveZenToolStripMenuItem.Enabled = true;
                SpacerNET.form.saveUncZenToolStrip.Enabled = true;
                SpacerNET.form.toolStripMenuExtractMesh.Enabled = true;
                SpacerNET.form.analyseWaynetToolStripMenuItem.Enabled = true;
                SpacerNET.form.playHeroToolStrip.Enabled = true;
                SpacerNET.form.rainToolStripMenuItem.Enabled = true;
                SpacerNET.form.stripSpecialFunctions.Enabled = true;
                SpacerNET.form.cameraCoordsToolStrip.Enabled = true;
                SpacerNET.form.dayTimeToolStrip.Enabled = true;
                SpacerNET.form.toolStripMenuResetWorld.Enabled = true;
                SpacerNET.form.compileWorldToolStrip.Enabled = SpacerNET.form.IsWorldCanBeCompiled();
                SpacerNET.form.compileLightToolStrip.Enabled = true;

                SpacerNET.pfxWin.ToggleSelectPFX(true);
                SpacerNET.errorForm.ToggleInterface(true);
                SpacerNET.vobCatForm.ToggleInterface(true);
                SpacerNET.uvForm.ToggleInterface(true);
            }



        }

       

        private void toolStripMenuItem5_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;

            item.Checked = !item.Checked;

            toolStripButtonVobs.Checked = item.Checked;

            Imports.Stack_PushString("showVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            
        }

        private void toolStripMenuItem6_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;

            item.Checked = !item.Checked;

            toolStripButtonWaynet.Checked = item.Checked;

            Imports.Stack_PushString("showWaynet");
            Imports.Extern_SetSetting( Convert.ToInt32(item.Checked));
            
        }

        private void toolStripMenuItem7_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;

            item.Checked = !item.Checked;

            toolStripButtonHelpVobs.Checked = item.Checked;

            Imports.Stack_PushString("showHelpVobs");
            Imports.Extern_SetSetting( Convert.ToInt32(item.Checked));
            
        }


        private void здрастеToolStripMenuItem_Click(object sender, EventArgs e)
        {
            
           SpacerNET.comLightWin.LoadSettings();
           SpacerNET.comLightWin.Show();
          
        }
        public void AddText(string text)
        {
            
            SpacerNET.infoWin.AddText(text);
            Application.DoEvents();
        }

        public void AddText(string text, Color color)
        {

            SpacerNET.infoWin.AddText(text, color);
            Application.DoEvents();
        }


        private void toolStripButton2_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("showWaynet");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem6.Checked = item.Checked;
            
        }

        private void toolStripButton3_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("showHelpVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem7.Checked = item.Checked;
            
        }

        private void toolStripButton4_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;
            Imports.Stack_PushString("showVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem5.Checked = item.Checked;
            
        }



        

        private void toolStrip1_MouseEnter(object sender, EventArgs e)
        {
            SpacerNET.form.Focus();
        }




        

        private void сохранитьZENToolStripMenuItem_Click(object sender, EventArgs e)
        {
         

            saveFileDialog.Filter = Constants.FILE_FILTER_SAVE_ZEN;

            //saveFileDialog1.InitialDirectory = Directory.GetCurrentDirectory() + "../_WORK/DATA/Worlds/";


            if (Imports.Extern_CheckBadVisuals() == 1)
            {
                DialogResult result = MessageBox.Show(
                          Localizator.Get("CHECK_EMPTY_VISUALS_SAFE"),
                          Localizator.Get("groupBoxInfo"),

                          MessageBoxButtons.YesNo,
                          MessageBoxIcon.Information,
                          MessageBoxDefaultButton.Button1,
                          MessageBoxOptions.DefaultDesktopOnly
                    );

                if (result == DialogResult.No)
                {
                    return;
                }

                Application.DoEvents();
            }

            Imports.Stack_PushString("zenzPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            saveFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);
            saveFileDialog.RestoreDirectory = true;
            saveFileDialog.FilterIndex = 0;
            //Console.WriteLine(openFileDialog1.InitialDirectory);

            if (currentWorldName.Contains("_VOBS_"))
            {
                currentWorldName = currentWorldName.Replace("_VOBS_", "");
            }



            string zenName = Utils.GetZenName(currentWorldName);

            if (zenName.Contains(".3DS"))
            {
                zenName = zenName.Replace(".3DS", "");
            }


            //Path.GetFileName(currentWorldName.Replace(".zen", "").Replace(".ZEN", ""));


            if (!Utils.IsValidFileName(zenName, out string err))
            {
                Imports.Stack_PushString(Localizator.Get("WIN_MESSAGE_ERROR_2"));
                Imports.Extern_PrintRed();

                MessageBox.Show(this, err, Localizator.Get("WIN_MESSAGE_ERROR_2"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }


            //zenName = Utils.CorrectZenName(zenName);
            saveFileDialog.FileName = zenName;


            if (saveFileDialog.ShowDialog(this) == DialogResult.OK)
            {
                // uncompiled zen
                if (saveFileDialog.FilterIndex == 1)
                {

                }
                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(saveFileDialog.FileName))));
                Imports.Stack_PushString("zenzPath");
                Imports.Extern_SetSettingStr();


                Imports.Stack_PushString(Utils.FixPath((saveFileDialog.FileName)));
                Imports.Stack_PushString("openLastZenPath");
                Imports.Extern_SetSettingStr();

                string filePath = saveFileDialog.FileName;
                string selectedFileName = Path.GetFileName(saveFileDialog.FileName);


                Imports.Stack_PushString("fullPathTitle");

                if (Imports.Extern_GetSetting() != 0)
                {
                    SpacerNET.form.UpdateSpacerCaption(filePath);
                }
                else
                {
                    UpdateSpacerCaption(selectedFileName);
                }

               


                if (saveFileDialog.FilterIndex == 2)
                {
                    //filePath = filePath.Replace(".zen", "") + "_vobs.zen";
                }

                bool sortPolys = true;

                int polysCountLoc = Imports.Extern_GetPolysCount();

                //ConsoleEx.WriteLineRed("Polys: " + polysCountLoc + " Check: " + SpacerNET.settingsMain.GetFlag("checkBoxShowPolysSort"));


                ToggleWindowOnTop(true);

                if (SpacerNET.settingsMain.GetFlag("checkBoxShowPolysSort") && polysCountLoc >= 200000)
                {
                    DialogResult result = MessageBox.Show(
                          Localizator.Get("CHECK_SORTING_POLYS"),
                          Localizator.Get("groupBoxInfo"),

                          MessageBoxButtons.YesNo,
                          MessageBoxIcon.Information,
                          MessageBoxDefaultButton.Button1,
                          MessageBoxOptions.DefaultDesktopOnly
                    );

                    if (result == DialogResult.No)
                    {
                        sortPolys = false;
                    }
                    Application.DoEvents();

                }

                ToggleWindowOnTop(false);


                Stopwatch s = new Stopwatch();
                s.Start();


               // ConsoleEx.WriteLineGreen(selectedFileName + " " + Localizator.Get("IS_SAVING"));
                SpacerNET.form.AddText(selectedFileName + " " + Localizator.Get("IS_SAVING"));

                MainMenuInterfaceToggle(false);

                Imports.Stack_PushString(filePath);
                Imports.Stack_PushInt(Convert.ToInt32(sortPolys));
                Imports.Extern_SaveWorld( saveFileDialog.FilterIndex - 1);

                MainMenuInterfaceToggle(true);

                s.Stop();

                Utils.PrintTimeInfo("saveZenTime", s.Elapsed.Ticks);


            }
            
        }

        public void ToggleWindowOnTop(bool toggle)
        {
            this.TopMost = toggle;
        }


        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            CloseApp();
            e.Cancel = true;
        }

        private void toolStripMenuItem1_Click(object sender, EventArgs e)
        {
            bool firstMesh = true;
            int countLoaded = 0;
            Stopwatch sAll = new Stopwatch();

            openFileDialog.Filter = Constants.FILE_FILTER_OPEN_MESH;
            

            Imports.Stack_PushString("meshPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());
            //MessageBox.Show(path);

            openFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);

            openFileDialog.RestoreDirectory = true;
            openFileDialog.FileName = String.Empty;
            openFileDialog.Multiselect = true;


            if (openFileDialog.ShowDialog(this) == DialogResult.OK)
            {


                string filePathCheck = openFileDialog.FileName;

                if (!Utils.IsPathWorkFolder(filePathCheck))
                {
                    MessageBox.Show(Localizator.Get("WORK_PATH_ERROR"));
                    return;
                }




                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialog.FileName))));
                Imports.Stack_PushString("meshPath");
                Imports.Extern_SetSettingStr();

                ResetInterface();
                UpdateSpacerCaption(openFileDialog.SafeFileName);

                MainMenuInterfaceToggle(false);
                sAll.Start();

               

                Stopwatch s = new Stopwatch();

                foreach (string filePath in openFileDialog.FileNames)
                { 
                    s.Reset();
                    s.Start();

                    string fileNameCurrent = Path.GetFileName(filePath).ToUpper();

                    if (!fileNameCurrent.EndsWith(".3DS"))
                    {
                        continue;
                    }

                    SpacerNET.form.AddText(fileNameCurrent + " " + Localizator.Get("isLoading"), Color.FromArgb(255, 255, 0, 0));

                    currentWorldName = fileNameCurrent;

                    if (firstMesh)
                    {
                        firstMesh = false;

                        Imports.Stack_PushString(filePath);
                        Imports.Extern_LoadMesh();
                    }
                    else
                    {
                        Imports.Stack_PushString(filePath);
                        Imports.Extern_MergeMesh();
                    }

                    countLoaded++;



                    s.Stop();

                    Utils.PrintTimeInfo("loadMeshTime", s.Elapsed.Ticks);

                }


                MainMenuInterfaceToggle(true);
                sAll.Stop();

                if (countLoaded > 1)
                {
                    SpacerNET.form.AddText("==============");
                    Utils.PrintTimeInfo("loadMeshTimeAll", s.Elapsed.Ticks);
                }
                

                Imports.Stack_PushString("CS_IAI_ME_ME");
                Imports.Extern_PlaySound();


                SpacerNET.form.toolStripMenuItemMerge.Enabled = true;
                SpacerNET.form.compileWorldToolStrip.Enabled = SpacerNET.form.IsWorldCanBeCompiled(); ;
                SpacerNET.form.dayTimeToolStrip.Enabled = true;
                SpacerNET.form.toolStripMenuResetWorld.Enabled = true;
                SpacerNET.form.toolStripMenuItemMergeMesh.Enabled = true;
                meshOpenFirst = true;
                currentWorldName = openFileDialog.SafeFileName;
            }

            openFileDialog.Multiselect = false;


        }

        private void toolStripMenuItem8_Click(object sender, EventArgs e)
        {

            if (Imports.Extern_IsWorldCompiled() == 1)
            {
                MessageBox.Show(Localizator.Get("WIN_COMPWORLD_ALREADY_COMP"));
                return;
            }

            openFileDialog.Filter = Constants.FILE_FILTER_MERGE_VOBS;
            openFileDialog.Multiselect = false;


            Imports.Stack_PushString("vobsPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            //MessageBox.Show(path);

            openFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);
            openFileDialog.RestoreDirectory = true;

            if (openFileDialog.ShowDialog(this) == DialogResult.OK)
            {
                string filePath = openFileDialog.FileName;

                if (!Utils.IsPathWorkFolder(filePath))
                {
                    MessageBox.Show(Localizator.Get("WORK_PATH_ERROR"));
                    return;
                }

                string vobsPathSave = Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialog.FileName)));

                Imports.Stack_PushString(vobsPathSave);
                Imports.Stack_PushString("vobsPath");
                Imports.Extern_SetSettingStr();

                string zenName = openFileDialog.SafeFileName;

                if (zenName.Contains("_VOBS_"))
                {
                    zenName = zenName.Replace("_VOBS_", "");
                }

                UpdateSpacerCaption(openFileDialog.SafeFileName);


                Stopwatch sAll = new Stopwatch();
                sAll.Start();
                MainMenuInterfaceToggle(false);
                ResetInterface();


                SpacerNET.form.AddText(openFileDialog.SafeFileName + " " + Localizator.Get("isLoading"), Color.FromArgb(255, 255, 0, 0));

                currentWorldName = openFileDialog.SafeFileName;

                Imports.Stack_PushString(filePath);
                Imports.Extern_MergeZen();

                sAll.Stop();

                MainMenuInterfaceToggle(true);

                Utils.PrintTimeInfo("mergeZenTime", sAll.Elapsed.Ticks);


                toolStripMenuItemMerge.Enabled = true;
                SpacerNET.form.compileWorldToolStrip.Enabled = SpacerNET.form.IsWorldCanBeCompiled();
                toolStripMenuResetWorld.Enabled = true;

                openFileDialog.Multiselect = false;

                Imports.Stack_PushString("autoCompileWorldLight");
                int autoCompile = Imports.Extern_GetSetting();

                if (autoCompile == 1)
                {
                    SpacerNET.compWorldWin.OnWorldCompile();


                }
            }

            
        }

        private void toolStripMenuItem9_Click(object sender, EventArgs e)
        {

            DialogResult res = MessageBox.Show(Localizator.Get("askReset"), Localizator.Get("confirmation"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);

            if (res == DialogResult.OK)
            {
                SpacerNET.form.MainMenuInterfaceToggle(false);
                currentWorldName = "";
                UpdateSpacerCaption(currentWorldName);
                ResetInterface();
                Imports.Extern_ResetWorld();
                SpacerNET.form.MainMenuInterfaceToggle(true);
            }

           
            
        }

    

        private void компиляцияМираToolStripMenuItem_Click(object sender, EventArgs e)
        {
            
             SpacerNET.compWorldWin.LoadSettings();
             SpacerNET.compWorldWin.Show();
           
        }


        private void прыгнутьНа000КоординатыToolStripMenuItem_Click(object sender, EventArgs e)
        {

            Imports.Stack_PushFloat(0);
            Imports.Stack_PushFloat(0);

            Imports.Stack_PushFloat(0);
            Imports.Stack_PushFloat(0);
            Imports.Stack_PushFloat(0);

            Imports.Extern_SetCameraPos();
        }



        private void toolStripButtonInfo_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.infoWin.Visible)
            {
                SpacerNET.infoWin.Hide();
                btn.Checked = false;
            }
            else
            {
                SpacerNET.infoWin.Show();
                btn.Checked = true;
            }
        }

        private void toolStripButtonBig_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;
            if (SpacerNET.objectsWin.Visible)
            {
                btn.Checked = false;
                SpacerNET.objectsWin.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.objectsWin.Show();
            }
        }

        private void toolStripButtonSound_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            


            if (SpacerNET.soundWin.Visible)
            {
                btn.Checked = false;
                Properties.Settings.Default.SoundWinLocation = SpacerNET.soundWin.Location;
                SpacerNET.soundWin.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.soundWin.Show();
            }



            if (Properties.Settings.Default.SoundWinLocation != null)
            {
                SpacerNET.soundWin.Location = Properties.Settings.Default.SoundWinLocation;
            }
        }

        private void toolStripButtonTree_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.objTreeWin.Visible)
            {
                btn.Checked = false;
                SpacerNET.objTreeWin.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.objTreeWin.Show();
            }
        }

        private void toolStripButton8_Click_1(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.propWin.Visible)
            {
                btn.Checked = false;
                SpacerNET.propWin.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.propWin.Show();
            }
        }

        private void toolStripButton9_Click_1(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.vobList.Visible)
            {
                btn.Checked = false;
                SpacerNET.vobList.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.vobList.Show();
            }
        }


        [DllExport]
        public static void Menu_Toggle(int type)
        {
            ToggleMenuType toggleType = (ToggleMenuType)type;

            switch (toggleType)
            {
                case ToggleMenuType.ToggleVobs: SpacerNET.form.toolStripButtonVobs_Click(SpacerNET.form.toolStripButtonVobs, null);  break;
                case ToggleMenuType.ToggleWaynet: SpacerNET.form.toolStripButtonWaynet_Click(SpacerNET.form.toolStripButtonWaynet, null); break;
                case ToggleMenuType.ToggleHelpers: SpacerNET.form.toolStripButtonHelpVobs_Click(SpacerNET.form.toolStripButtonHelpVobs, null); break;
                case ToggleMenuType.ToggleBbox: SpacerNET.form.toolStripButtonBBox_Click_1(SpacerNET.form.toolStripButtonBBox, null); break;
                case ToggleMenuType.ToggleInvis: SpacerNET.form.toolStripButtonInvisible_Click(SpacerNET.form.toolStripButtonInvisible, null); break;
            }

        }


        private void toolStripButtonVobs_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("showVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem5.Checked = item.Checked;
            
        }

        private void toolStripButtonWaynet_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("showWaynet");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem6.Checked = item.Checked;
            
        }

        private void toolStripButtonHelpVobs_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;
            Imports.Stack_PushString("showHelpVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            toolStripMenuItem7.Checked = item.Checked;
            
        }

        private void toolStripButtonBBox_Click_1(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;
            Imports.Stack_PushString("drawBBoxGlobal");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            
        }

        private void toolStripButtonInvisible_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("showInvisibleVobs");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
            
        }

        // Overlap pick menu (engine: SpacerApp::TryShowPickMenu). Stack protocol (LIFO):
        // count pushed last, rows last-to-first; one row = "addr|name|visual|dist m".
        [DllExport]
        public static void ShowPickMenu()
        {
            int count = Imports.Stack_PeekInt();

            ConsoleEx.WriteLineGreen("[PICK] ShowPickMenu: count=" + count);

            if (count <= 0)
                return;

            var rows = new string[count];

            for (int i = 0; i < count; i++)
                rows[i] = Imports.Stack_PeekString();

            var menu = new ToolStripDropDown();

            for (int i = 0; i < count; i++)
            {
                string[] parts = rows[i].Split('|');

                if (parts.Length < 4)
                    continue;

                string name = parts[1];
                string visual = parts[2];
                string label = name.Length > 0 ? name + "  " + visual : visual;

                if (label.Length == 0)
                    label = "?";

                var item = new ToolStripMenuItem(label + "   " + parts[3] + " m");
                item.Tag = parts[0];
                item.Click += PickMenuItem_Click;
                item.MouseEnter += PickMenuItem_Hover;
                menu.Items.Add(item);
            }

            if (menu.Items.Count == 0)
            {
                ConsoleEx.WriteLineGreen("[PICK] ShowPickMenu: no valid rows");
                return;
            }

            // the engine blocks map picks while the menu is open; releasing
            // that block (and the hover highlight) happens on close
            menu.Closed += PickMenu_Closed;
            menu.MouseLeave += PickMenu_HoverOff;

            ConsoleEx.WriteLineGreen("[PICK] menu shown: " + menu.Items.Count);

            menu.Show(Cursor.Position);
        }

        private static void PickMenuItem_Click(object sender, EventArgs e)
        {
            var item = sender as ToolStripMenuItem;

            if (item != null && item.Tag != null)
            {
                ConsoleEx.WriteLineGreen("[PICK] menu selected: " + item.Tag);
                Imports.Extern_SelectVobFromMenu(Convert.ToUInt32(item.Tag));
            }
        }

        private static void PickMenuItem_Hover(object sender, EventArgs e)
        {
            var item = sender as ToolStripMenuItem;

            if (item != null && item.Tag != null)
                Imports.Extern_PickMenuHover(Convert.ToUInt32(item.Tag));
        }

        private static void PickMenu_HoverOff(object sender, EventArgs e)
        {
            Imports.Extern_PickMenuHover(0);
        }

        private static void PickMenu_Closed(object sender, EventArgs e)
        {
            Imports.Extern_PickMenuClosed();
        }

        private void ToolStripMenuTimeMorning_Click(object sender, EventArgs e)
        {
            Imports.Extern_SetTime(7, 0);
        }

        private void ToolStripMenuTimeDay_Click(object sender, EventArgs e)
        {
            Imports.Extern_SetTime(12, 0);
        }

        private void ToolStripMenuTimeEvening_Click(object sender, EventArgs e)
        {
            Imports.Extern_SetTime(17, 0);
        }

        private void ToolStripMenuTimeNight_Click(object sender, EventArgs e)
        {
            Imports.Extern_SetTime(0, 0);
        }

        private void анализWaynetToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Imports.Extern_AnalyseWaynet();

            string resultStr = Imports.Stack_PeekString();

            if (resultStr.Length == 0)
            {
                MessageBox.Show(Localizator.Get("waynetMsg"));
            }
            else
            {
                MessageBox.Show(resultStr);
            }
        }

        private void игратьЗаГерояToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Imports.Extern_PlayHero();
        }

        public static Image CaptureScreens(params Screen[] screens)
        {
            if (screens == null || screens.Length == 0)
                throw new ArgumentNullException("screens");

            // Order them in logical left-to-right fashion.
            var orderedScreens = screens.OrderBy(s => s.Bounds.Left).ToList();
            // Calculate the total width needed to fit all the screen into a single image
            var totalWidth = orderedScreens.Sum(s => s.Bounds.Width);
            // In order to handle screens of different sizes, make sure to make the Bitmap large enough to fit the tallest screen
            var maxHeight = orderedScreens.Max(s => s.Bounds.Top + s.Bounds.Height);

            var bmp = new Bitmap(totalWidth, maxHeight);
            int offset = 0;

            // Copy each screen to the bitmap
            using (var g = Graphics.FromImage(bmp))
            {
                foreach (var screen in orderedScreens)
                {
                    g.CopyFromScreen(screen.Bounds.Left, screen.Bounds.Top, offset, screen.Bounds.Top, screen.Bounds.Size);
                    offset += screen.Bounds.Width;
                }
            }

            return bmp;
        }


        private void toolStripTop_MouseClick(object sender, MouseEventArgs e)
        {
            Imports.Extern_ClearMouseClick();
        }

        private void menuStripTopMain_MouseClick(object sender, MouseEventArgs e)
        {
            Imports.Extern_ClearMouseClick();
        }

        private void menuStripTopMain_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            Imports.Extern_ClearMouseClick();
        }

        private void toolStripTop_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            Imports.Extern_ClearMouseClick();
        }

        private void оПрограммеToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Spacer.NET (version " + Constants.SPACER_VERSION + ") by Liker, 2020-2026", Localizator.Get("MENU_TOP_ABOUT"));
        }

        private void enterCoordsToolStipMenuItem_Click(object sender, EventArgs e)
        {
            SpacerNET.camCoordsWin.Show();
        }

        // Settings -> Main: the whole settings page.
        private void mainToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SpacerNET.settingsMain.ShowSettings(null);
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {

            //dont manage keys while is in game mode (controlling the player)
            if (Imports.Extern_IsGameModActive() != 0)
            {
                //ConsoleEx.WriteLineRed(e.KeyCode.ToString());
                e.Handled = true;
                e.SuppressKeyPress = e.Alt;
            }
   
            /*
            if (e.KeyCode == Keys.S && e.Control)
            {
                сохранитьZENToolStripMenuItem_Click(null, null);
                e.Handled = true;
            }
            */
        }

        

        private void keyBindingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SpacerNET.keysWin.Show();
        }

        private void русскийToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.Language = (int)LangEnum.RU;
            Properties.Settings.Default.Save();

            Localizator.SetLanguage(LangEnum.RU);
            Localizator.UpdateInterface();
        }

        private void englishToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.Language = (int)LangEnum.EN;
            Properties.Settings.Default.Save();

            Localizator.SetLanguage(LangEnum.EN);
            Localizator.UpdateInterface();
        }

        private void deutscheToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.Language = (int)LangEnum.DE;
            Properties.Settings.Default.Save();

            Localizator.SetLanguage(LangEnum.DE);
            Localizator.UpdateInterface();
        }

        private void polskiToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.Language = (int)LangEnum.PL;
            Properties.Settings.Default.Save();

            Localizator.SetLanguage(LangEnum.PL);
            Localizator.UpdateInterface();
        }

        private void czechToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.Language = (int)LangEnum.CZ;
            Properties.Settings.Default.Save();

            Localizator.SetLanguage(LangEnum.CZ);
            Localizator.UpdateInterface();
        }

        private void toolStripButtonInfo_CheckedChanged(object sender, EventArgs e)
        {

        }

        private void toolStripSeparator6_Click(object sender, EventArgs e)
        {

        }

        private void toolStripMenuItemMergeMesh_Click(object sender, EventArgs e)
        {
            openFileDialog.Filter = Constants.FILE_FILTER_OPEN_MESH;

            Imports.Stack_PushString("meshPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            openFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);

            openFileDialog.RestoreDirectory = true;
            openFileDialog.FileName = String.Empty;
            openFileDialog.Multiselect = true;

            if (openFileDialog.ShowDialog(this) == DialogResult.OK)
            {


                string filePathCheck = openFileDialog.FileName;

                if (!Utils.IsPathWorkFolder(filePathCheck))
                {
                    MessageBox.Show(Localizator.Get("WORK_PATH_ERROR"));
                    return;
                }




                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(openFileDialog.FileName))));
                Imports.Stack_PushString("meshPath");
                Imports.Extern_SetSettingStr();


                Stopwatch sAll = new Stopwatch();
                sAll.Start();

                MainMenuInterfaceToggle(false);

                foreach (string filePath in openFileDialog.FileNames)
                {



                    Stopwatch s = new Stopwatch();
                    s.Start();

                    string fileNameCurrent = Path.GetFileName(filePath).ToUpper();

                    if (!fileNameCurrent.EndsWith(".3DS"))
                    {
                        continue;
                    }

                    SpacerNET.form.AddText(fileNameCurrent + " " + Localizator.Get("isLoading"), Color.FromArgb(255, 255, 0, 0));

                    currentWorldName = fileNameCurrent;

                    Imports.Stack_PushString(filePath);
                    Imports.Extern_MergeMesh();

                    s.Stop();


                    Utils.PrintTimeInfo("loadMeshTime", s.Elapsed.Ticks);
                }


                MainMenuInterfaceToggle(true);
                sAll.Stop();

                SpacerNET.form.AddText("==============");
                Utils.PrintTimeInfo("loadMeshTimeAll", sAll.Elapsed.Ticks);

                Imports.Stack_PushString("CS_IAI_ME_ME");
                Imports.Extern_PlaySound();

            }

            openFileDialog.Multiselect = false;
        }

        private void pfxEditorToolStrip_Click(object sender, EventArgs e)
        {
            SpacerNET.pfxWin.Show();
            SpacerNET.pfxWin.LoadAllPfx();
        }

    

        private void freezeTimeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;

            item.Checked = !item.Checked;

            Imports.Stack_PushString("holdTime");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));

            Imports.Extern_FreezeTime(Convert.ToInt32(item.Checked));
        }

        public void UncheckRenderMode()
        {
            for (int i = 0; i < renderModeToolStripMenuItem.DropDownItems.Count; i++)
            {
                var element = renderModeToolStripMenuItem.DropDownItems[i] as ToolStripMenuItem;

                if (element != null)
                {
                    element.Checked = false;
                }

            }
        }
        private void normalToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;


            UncheckRenderMode();
            item.Checked = true;
            Imports.Extern_SetRenderMode(0);
        }

        private void mATERIALWIREToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;
            UncheckRenderMode();
            item.Checked = true;
            Imports.Extern_SetRenderMode(1);
        }

        private void fLATToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;
            UncheckRenderMode();
            item.Checked = true;
            Imports.Extern_SetRenderMode(2);
        }

        private void wIREToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem item = sender as ToolStripMenuItem;
            UncheckRenderMode();
            item.Checked = true;
            Imports.Extern_SetRenderMode(3);
        }

        private void toolStripButtonMaterial_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            if (SpacerNET.matFilterWin.Visible)
            {
                Imports.Stack_PushString(Localizator.Get("noSelectToolNowFilterMat"));
                Imports.Extern_PrintRed();
                return;
            }


            item.Checked = !item.Checked;

            Imports.Stack_PushString("bToggleWorkMode");


            if (item.Checked)
            {
                toolStripButtonGrass.Checked = false;
                toolStripButtonMulti.Checked = false;
            }
   

            int mode = item.Checked ? 1 : 0;
            Imports.Extern_SetSetting(mode);

            if (!item.Checked)
            { 
                Imports.Extern_OnExitPolySelectMod();
            }
            
        }

        private void toolStripButtonGrass_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            if (SpacerNET.matFilterWin.Visible)
            {
                Imports.Stack_PushString(Localizator.Get("noSelectToolNowFilterMat"));
                Imports.Extern_PrintRed();
                return;
            }

            item.Checked = !item.Checked;

            int mode = item.Checked ? 2 : 0;


            if (item.Checked)
            {
                SpacerNET.grassWin.Show();

                toolStripButtonMaterial.Checked = false;
                toolStripButtonMulti.Checked = false;
            }
            else
            {
                Properties.Settings.Default.GrassWinLocation = SpacerNET.grassWin.Location;
                SpacerNET.grassWin.Hide();
            }

            (toolStripTop.Items[16] as ToolStripButton).Checked = false;

            Imports.Stack_PushString("bToggleWorkMode");
            Imports.Extern_SetSetting(mode);

            if (Properties.Settings.Default.GrassWinLocation != null)
            {
                SpacerNET.grassWin.Location = Properties.Settings.Default.GrassWinLocation;
            }
        }

        private void toolStripButtonGratt_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            item.Checked = !item.Checked;

            if (Imports.Extern_IsGothic_1() == 1)
            {
                MessageBox.Show("No G1 SUPPORT!");
                return;
            }

            Imports.Stack_PushString("bToggleNewController");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
        }

        private void saveUncZenToolStrip_Click(object sender, EventArgs e)
        {
            if (currentWorldName.Length == 0)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_MESSAGE_ERROR_0"));
                Imports.Extern_PrintRed();
                return;
            }


            if (Imports.Extern_CheckBadVisuals() == 1)
            {
                DialogResult result = MessageBox.Show(
                          Localizator.Get("CHECK_EMPTY_VISUALS_SAFE"),
                          Localizator.Get("groupBoxInfo"),

                          MessageBoxButtons.YesNo,
                          MessageBoxIcon.Information,
                          MessageBoxDefaultButton.Button1,
                          MessageBoxOptions.DefaultDesktopOnly
                    );

                if (result == DialogResult.No)
                {
                    return;
                }

                Application.DoEvents();
            }

            saveFileDialog.Filter = Constants.FILE_FILTER_SAVE_ZEN_UNC;


            Imports.Stack_PushString("zenzPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            saveFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);
            saveFileDialog.RestoreDirectory = true;
            saveFileDialog.FilterIndex = 0;
            //Console.WriteLine(openFileDialog1.InitialDirectory);

            if (currentWorldName.Contains("_VOBS_"))
            {
                currentWorldName = currentWorldName.Replace("_VOBS_", "");
            }

            string zenName = Utils.GetZenName(currentWorldName);


            //Path.GetFileName(currentWorldName.Replace(".zen", "").Replace(".ZEN", ""));


            if (!Utils.IsValidFileName(zenName, out string err))
            {
                Imports.Stack_PushString(Localizator.Get("WIN_MESSAGE_ERROR_2"));
                Imports.Extern_PrintRed();

                MessageBox.Show(this, err, Localizator.Get("WIN_MESSAGE_ERROR_2"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            //zenName = Utils.CorrectZenName(zenName);
            saveFileDialog.FileName = "_VOBS_" + zenName;

            if (saveFileDialog.ShowDialog(this) == DialogResult.OK)
            {

                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(saveFileDialog.FileName))));
                Imports.Stack_PushString("zenzPath");
                Imports.Extern_SetSettingStr();


                Imports.Stack_PushString(Utils.FixPath((saveFileDialog.FileName)));
                Imports.Stack_PushString("openLastZenPath");
                Imports.Extern_SetSettingStr();

                string filePath = saveFileDialog.FileName;
                string selectedFileName = Path.GetFileName(saveFileDialog.FileName);

                Stopwatch s = new Stopwatch();
                s.Start();


                // ConsoleEx.WriteLineGreen(selectedFileName + " " + Localizator.Get("IS_SAVING"));
                SpacerNET.form.AddText(selectedFileName + " " + Localizator.Get("IS_SAVING"));

                Imports.Stack_PushString(filePath);
                Imports.Stack_PushInt(1); // the option of how to sort the polys, 1 here for the sake of generality
                Imports.Extern_SaveWorld(1);

                s.Stop();

                Utils.PrintTimeInfo("saveVobsTime", s.Elapsed.Ticks);


            }
        }

        private void toolStripButtonMulti_Click(object sender, EventArgs e)
        {
            ToolStripButton item = sender as ToolStripButton;

            if (SpacerNET.matFilterWin.Visible)
            {
                Imports.Stack_PushString(Localizator.Get("noSelectToolNowFilterMat"));
                Imports.Extern_PrintRed();
                return;
            }

            item.Checked = !item.Checked;

            int mode = item.Checked ? 3 : 0;
            multiSelectionWindow.UpdateLanguage();

            if (item.Checked)
            {
                toolStripButtonMaterial.Checked = false;
                toolStripButtonGrass.Checked = false;
            }

            Imports.Stack_PushString("bToggleWorkMode");
            Imports.Extern_SetSetting(mode);
            RefreshMultiSelectionWindow();
        }

        private void toolStripMenuExtractMesh_Click(object sender, EventArgs e)
        {
            if (currentWorldName.Length == 0)
            {
                Imports.Stack_PushString(Localizator.Get("WIN_MESSAGE_ERROR_0"));
                Imports.Extern_PrintRed();
                return;
            }

            saveFileDialog.Filter = Constants.FILE_FILTER_SAVE_ONLY_MESH;


            Imports.Stack_PushString("meshPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            saveFileDialog.InitialDirectory = Utils.GetInitialDirectory(path);
            saveFileDialog.RestoreDirectory = true;
            saveFileDialog.FilterIndex = 0;

            string zenName = Utils.GetZenName(currentWorldName);

            //ConsoleEx.WriteLineRed(zenName);
            zenName = zenName.Replace(".ZEN", ".MSH");

            if (!Utils.IsValidFileName(zenName, out string err))
            {
                Imports.Stack_PushString(Localizator.Get("WIN_MESSAGE_ERROR_2"));
                Imports.Extern_PrintRed();

                MessageBox.Show(this, err, Localizator.Get("WIN_MESSAGE_ERROR_2"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            saveFileDialog.FileName = zenName;

            if (saveFileDialog.ShowDialog(this) == DialogResult.OK)
            {


                string pathSave = Utils.FixPath(Path.GetDirectoryName(Utils.FixPath(saveFileDialog.FileName)));

                string selectedPath = Utils.FixPath(Path.GetFullPath(saveFileDialog.FileName));
                string appDirectory = Utils.FixPath(Path.GetDirectoryName(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath)))) + Constants.FILE_PATH_SAVE_VOB_MESH;

                //Console.WriteLine(selectedPath);
                //Console.WriteLine(appDirectory);

                if (!selectedPath.StartsWith(appDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(Localizator.Get("MSG_COMMON_FILE_PATH_SAVE_LOCATION_MESH"));
                    return;
                }


                string filePath = saveFileDialog.FileName;
                string selectedFileName = Path.GetFileName(saveFileDialog.FileName);

                Stopwatch s = new Stopwatch();
                s.Start();


                // ConsoleEx.WriteLineGreen(selectedFileName + " " + Localizator.Get("IS_SAVING"));
                SpacerNET.form.AddText(selectedFileName + " " + Localizator.Get("IS_SAVING"));

                Imports.Stack_PushString(filePath);

                Imports.Extern_SaveMesh();

                s.Stop();

                string timeSpend = string.Format("{0:HH:mm:ss.fff}", new DateTime(s.Elapsed.Ticks));
                SpacerNET.form.AddText(Localizator.Get("saveMeshTime") + " (" + timeSpend + ")", Color.Green);
                ConsoleEx.WriteLineGreen(Localizator.Get("saveMeshTime") + " (" + timeSpend + ")");

            }
        }

        private void testCoordsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            
            ConsoleEx.WriteLineRed("objTreeWin.Location: " + SpacerNET.objTreeWin.Location);
            ConsoleEx.WriteLineRed("objectsWin.Location: " + SpacerNET.objectsWin.Location);
            ConsoleEx.WriteLineRed("vobList.Location: " + SpacerNET.vobList.Location);
            ConsoleEx.WriteLineRed("infoWin.Location: " + SpacerNET.infoWin.Location);
            ConsoleEx.WriteLineRed("propWin.Location: " + SpacerNET.propWin.Location);
            ConsoleEx.WriteLineRed("grassWin.Location: " + SpacerNET.grassWin.Location);
        }

        private void resetWinPos_Click(object sender, EventArgs e)
        {

            

            
        }

        private void сброситьПоложениЕоконToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(Localizator.Get("askSure"), Localizator.Get("confirmation"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);

            if (res == DialogResult.OK)
            {

                SpacerNET.objTreeWin.Location = new Point(0, 300);
                SpacerNET.objectsWin.Location = new Point(0, 300);
                SpacerNET.vobList.Location = new Point(0, 300);
                SpacerNET.infoWin.Location = new Point(0, 300);
                SpacerNET.propWin.Location = new Point(0, 300);
                SpacerNET.grassWin.Location = new Point(0, 300);
                SpacerNET.macrosWin.Location = new Point(200, 300);
                SpacerNET.matFilterWin.Location = new Point(200, 300);

            }
        }

        private void preset1ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(Localizator.Get("askSure"), Localizator.Get("confirmation"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);


            if (res == DialogResult.OK)
            {
               

                


                SpacerNET.objTreeWin.Show();
                SpacerNET.objectsWin.Show();
                SpacerNET.vobList.Show();
                SpacerNET.infoWin.Show();
                SpacerNET.propWin.Show();
                SpacerNET.macrosWin.Show();
                SpacerNET.matFilterWin.Show();
                

                SpacerNET.objTreeWin.Location = new Point(1510, 550);
                SpacerNET.objectsWin.Location = new Point(0, 622);
                SpacerNET.vobList.Location = new Point(570, 670);
                SpacerNET.infoWin.Location = new Point(890, 655);
                SpacerNET.propWin.Location = new Point(1572, 28);
                SpacerNET.grassWin.Location = new Point(1079, 603);
                SpacerNET.macrosWin.Location = new Point(200, 300);
                SpacerNET.matFilterWin.Location = new Point(200, 300);
                
            }
        }

        private void stripSpecialFormVobsVisuals_Click(object sender, EventArgs e)
        {

            string fileName = currentWorldName;

            fileName = fileName.Replace(".ZEN", "");
            fileName = fileName.Replace(".3DS", "");

            SaveFileDialog saveFileDialog1 = new SaveFileDialog();

            saveFileDialog1.Filter = Constants.FILE_FILTER_HTML;
            saveFileDialog1.FilterIndex = 1;
            saveFileDialog1.RestoreDirectory = true;
            saveFileDialog1.InitialDirectory = "./";
            saveFileDialog1.FileName = "_REPORT_" + fileName + ".html";

            if (saveFileDialog1.ShowDialog(this) == DialogResult.OK)
            {
                string path = Path.GetFullPath(saveFileDialog1.FileName);

                Imports.Stack_PushString(path);

                Imports.Extern_SaveVobVisualsUnique();

            }
        }

        private void toolStripButtonNoGrass_Click(object sender, EventArgs e)
        {
            Imports.Extern_ToggleNoGrass();
            ToolStripButton btn = sender as ToolStripButton;

            btn.Checked = !btn.Checked;
        }

        private void toolStripButton1_Click(object sender, EventArgs e)
        {
            
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.macrosWin.Visible)
            {
                btn.Checked = false;
                Properties.Settings.Default.MacrosWinLocation = SpacerNET.macrosWin.Location;
                SpacerNET.macrosWin.Hide();
            }
            else
            {
                btn.Checked = true;
                SpacerNET.macrosWin.Show();
            }



            if (Properties.Settings.Default.MacrosWinLocation != null)
            {
                SpacerNET.macrosWin.Location = Properties.Settings.Default.MacrosWinLocation;
            }

        }


        private void menuStrip1_MouseEnter(object sender, EventArgs e)
        {
            SpacerNET.form.Focus();

           
        }


        private void menuStripTopMain_MouseLeave(object sender, EventArgs e)
        {
            
        }

        private void menuStripTopMain_Enter(object sender, EventArgs e)
        {
            
        }

        private void menuStripTopMain_Leave(object sender, EventArgs e)
        {
            
        }

        private void menuStrip1_MouseMove(object sender, MouseEventArgs e)
        {
           
            
        }

        private void ToolStripMenuWorld_MouseMove(object sender, MouseEventArgs e)
        {
           
        }

        private void ToolStripMenuWorld_MouseLeave(object sender, EventArgs e)
        {
            
        }

        private void ToolStripMenuWorld_MouseEnter(object sender, EventArgs e)
        {
            
        }

        private void ToolStripMenuWorld_Click(object sender, EventArgs e)
        {

        }

        private void MainForm_MouseClick(object sender, MouseEventArgs e)
        {
           
        }



        public static bool IsMouseOverControl(Control c)
        {
            return c.ClientRectangle.Contains(c.PointToClient(Cursor.Position));
        }

        [DllExport]
        public static void TogglePickMaterialIcon(int val)
        {
            SpacerNET.form.toolStripButtonMaterial.Checked = Convert.ToBoolean(val);
        }

        // blocks clicks inside the windows
        [DllExport]
        public static int IsClickBlocked()
        {
            return IsSceneClickBlocked();
        }

        private static int IsSceneClickBlocked()
        {
            var form = SpacerNET.form;
            if (form == null) return 1;
            if (form.multiSelectionWindow != null && form.multiSelectionWindow.Visible
                && IsMouseOverControl(form.multiSelectionWindow)) return 1;
            if (form.toolStripTop.Visible && IsMouseOverControl(form.toolStripTop)) return 1;
            if (form.statusStripBottom.Visible && IsMouseOverControl(form.statusStripBottom)) return 1;
            int result = 0;
            var menuTop = SpacerNET.form.menuStripTopMain;


            if (IsMouseOverControl(menuTop))
            {
                result = 1;
                //ConsoleEx.WriteLineRed("over: " + menuTop.Name);
            }
            else if (menuTop.Items.Count > 0)
            {

                foreach (ToolStripItem toolItem in menuTop.Items)
                {
                    if (toolItem.Selected)
                    {
                        result = 1;
                        //ConsoleEx.WriteLineRed("over: " + menuTop.Name);
                        break;
                    }
                    else
                    {
                        ToolStripMenuItem itm = toolItem as ToolStripMenuItem;

                        if (itm != null)
                        {
                            if (itm.Selected)
                            {
                                result = 1;
                                //ConsoleEx.WriteLineRed("over menu: " + itm.Name);
                                break;
                            }
                            else
                            {
                                foreach (ToolStripItem subItem in itm.DropDownItems)
                                {
                                    if (subItem.Selected)
                                    {
                                        result = 1;
                                       // ConsoleEx.WriteLineRed("over sub: " + subItem.Name);
                                        break;
                                    }

                                    //ConsoleEx.WriteLineYellow(subItem.Name + " " + subItem.Text + " Sel: " + subItem.Selected);
                                }
                            }

                            
                        }
  
                        
                    }
                    
                }

                
            }

            // additional check: is the mouse over a visible tool-window?
            if (result == 0 && SpacerNET.windowsList != null)
            {
                foreach (Form window in SpacerNET.windowsList)
                {
                    if (window.Visible)
                    {
                        Rectangle windowRect = new Rectangle(window.Location, window.Size);
                        if (windowRect.Contains(Cursor.Position))
                        {
                            result = 1;
                            break;
                        }
                    }
                }
            }

            return result;
        }

        private void toolStripButtonFilter_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            if (SpacerNET.matFilterWin.Visible)
            {
                btn.Checked = false;
                Properties.Settings.Default.MatFilterWinLocation = SpacerNET.matFilterWin.Location;
                SpacerNET.matFilterWin.Hide();
                Imports.Extern_SetFilterMatActive(false);
            }
            else
            {
                btn.Checked = true;
                Imports.Extern_SetFilterMatActive(true);
                SpacerNET.matFilterWin.Show();
                
            }



            if (Properties.Settings.Default.MatFilterWinLocation != null)
            {
                SpacerNET.matFilterWin.Location = Properties.Settings.Default.MatFilterWinLocation;
            }
        }

        private void menuStripTopMain_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {

        }

        private void пресет2QuadHDToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(Localizator.Get("askSure"), Localizator.Get("confirmation"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);


            if (res == DialogResult.OK)
            {

                SpacerNET.objTreeWin.Show();
                SpacerNET.objectsWin.Show();
                SpacerNET.vobList.Show();
                SpacerNET.infoWin.Show();
                SpacerNET.propWin.Show();
                SpacerNET.macrosWin.Show();
                SpacerNET.matFilterWin.Show();


                SpacerNET.objTreeWin.Location = new Point(2159, 551);
                SpacerNET.objectsWin.Location = new Point(2, 963);
                SpacerNET.vobList.Location = new Point(645, 1028);
                SpacerNET.infoWin.Location = new Point(957, 1002);
                SpacerNET.propWin.Location = new Point(2212, 28);
                SpacerNET.grassWin.Location = new Point(1079, 603);
                SpacerNET.macrosWin.Location = new Point(200, 300);
                SpacerNET.matFilterWin.Location = new Point(200, 300);
            }
        }


        public void SetIconActive(string winName, bool active)
        {
            if (winName == "matfilter")
            {
                toolStripButtonFilter.Checked = active;
            }
            else if (winName == "macros")
            {
                toolStripButtonMacros.Checked = active;
            }
            else if (winName == "grass")
            {
                toolStripButtonGrass.Checked = active;
            }
            else if (winName == "sound")
            {
                toolStripButtonSound.Checked = active;
            }
            else if (winName == "info")
            {
                toolStripButtonInfo.Checked = active;
            }
            else if (winName == "object")
            {
                toolStripButtonBig.Checked = active;
            }
            else if (winName == "vobCont")
            {
                toolStripButtonVobCont.Checked = active;
            }
            else if (winName == "props")
            {
                toolStripButtonProps.Checked = active;
            }
            else if (winName == "objlist")
            {
                toolStripButtonTree.Checked = active;
            }

            
        }

        private void dayTimeToolStrip_TextChanged(object sender, EventArgs e)
        {
            
        }

        private void toolStripTextTimeSet_TextChanged(object sender, EventArgs e)
        {

            
        }

        private void toolStripTextTimeSet_KeyDown(object sender, KeyEventArgs e)
        {

           
        }

        private void toolStripTextTimeSet_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)13)
            {
                var box = sender as ToolStripTextBox;


                string text = box.Text.Trim();

                if (text.Contains(' '))
                {
                    var split = text.Split(' ');

                    if (split.Length == 2)
                    {
                        int h = 0;
                        int m = 0;

                        if (int.TryParse(split[0], out h))
                        {
                            if (int.TryParse(split[1], out m))
                            {
                                Imports.Extern_SetTime(h, m);
                            }
                        }
                    }

                }
            }
            
        }

        private void menuStripTopMain_KeyDown(object sender, KeyEventArgs e)
        {

        }

        [DllExport]
        public static void UpdateSpacerTitle()
        {
            string name = Imports.Stack_PeekString();

            SpacerNET.form.UpdateSpacerCaption(name);
        }

        private void toolStripVobVisualInfo_Click(object sender, EventArgs e)
        {
            ToolStripButton btn = sender as ToolStripButton;

            btn.Checked = !btn.Checked;

            Imports.Extern_ToggleVisualVobInfo(btn.Checked);
        }

        private void setFontUIToolStripMenuItem_Click(object sender, EventArgs e)
        {
            FontDialog fontDialogSelect = new FontDialog();

            if (mainUIFont != null)
            {
                fontDialogSelect.Font = mainUIFont;
            }
            else
            {
                fontDialogSelect.Font = this.Font;
            }

           

            if (fontDialogSelect.ShowDialog(this) == DialogResult.OK)
            {

                mainUIFont = fontDialogSelect.Font;

                if (mainUIFont != null)
                {
                    UpdateFontUI(mainUIFont);
                }
            }
        }

        public void UpdateFontUI(Font font)
        {
            this.Font = font;
            this.menuStripTopMain.Font = font;
            this.mainUIFont = font;


            //set default menu when using default font
            if (font.Size == 8.25f && font.Name == "Microsoft Sans Serif")
            {
                var menuFont = new Font("Segoe UI", 9.00f, FontStyle.Regular);
                this.menuStripTopMain.Font = menuFont;
            }
            

            SpacerNET.objectsWin.Font = font;
            SpacerNET.objTreeWin.Font = font;
            SpacerNET.infoWin.Font = font;
            SpacerNET.propWin.Font = font;
            SpacerNET.macrosWin.Font = font;
            SpacerNET.matFilterWin.Font = font;
            SpacerNET.settingsMain.Font = font;
            SpacerNET.soundWin.Font = font;
            SpacerNET.vobList.Font = font;
            SpacerNET.grassWin.Font = font;
            SpacerNET.keysWin.Font = font;
            SpacerNET.comLightWin.Font = font;
            SpacerNET.compWorldWin.Font = font;
            SpacerNET.errorForm.Font = font;
            SpacerNET.uvForm.Font = font;

            SpacerNET.vobCatForm.Font = font;
            SpacerNET.vobCatForm.formConf.Font = font;
            SpacerNET.vobCatForm.moveForm.Font = font;

            SpacerNET.pfxWin.Font = font;
            SpacerNET.pfxWin.OnFontUpdate();

            
            



            SaveFontToSettings();
        }

        private void resetDefaultToolStripMenuItem_Click(object sender, EventArgs e)
        {
            //Microsoft Sans Serif; 8,25pt
            var font = new Font("Microsoft Sans Serif", 8.25f, FontStyle.Regular);
            var menuFont = new Font("Segoe UI", 9.00f, FontStyle.Regular);

            UpdateFontUI(font);
            this.menuStripTopMain.Font = menuFont;


            SaveFontToSettings();
        }

        public void SaveFontToSettings()
        {
            TypeConverter converter = TypeDescriptor.GetConverter(typeof(Font));

            string fontString = converter.ConvertToString(this.Font);
            Properties.Settings.Default.MainFont = fontString;
        }

        private void setDefault10ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            scaleIconsSize = 1.0f;
            UpdateIconsSize(scaleIconsSize, true);
        }

        public void UpdateIconsSize(float size, bool setDefault)
        {
            if (setDefault)
            {
                toolStripTop.AutoSize = false;
                toolStripTop.ImageScalingSize = new Size(16, 16);
                toolStripTop.AutoSize = true;

            }
            else
            {
                int sizeIcon = (int)(Math.Ceiling(16 * size));

                toolStripTop.AutoSize = false;
                toolStripTop.ImageScalingSize = new Size(sizeIcon, sizeIcon);
                toolStripTop.AutoSize = true;
            }

            Properties.Settings.Default.IconsUIScale = size;

            toolStripTop.Refresh();
        }

        private void toolStripTextBoxScaleIconsUI_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)13)
            {
                var text = toolStripTextBoxScaleIconsUI.Text.Trim();

                text = text.Replace(',', '.');


                for (int i = 0; i < text.Length; i++)
                {
                    if (!Utils.IsNumberInput(text[i], true, false))
                    {
                        MessageBox.Show(Localizator.Get("FORM_ENTER_BAD_STRING_INPUT"));
                        return;
                    }
                }


                float number = float.Parse(text, CultureInfo.InvariantCulture);

                //MessageBox.Show(number.ToString());

                if (number >= 1.0)
                {
                    scaleIconsSize = number;
                    UpdateIconsSize(scaleIconsSize, false);
                }
            }
        }

        private void toolStripTextBoxScaleIconsUI_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButtonPfxEditor_Click(object sender, EventArgs e)
        {


            if (SpacerNET.pfxWin.Visible)
            {
                SpacerNET.pfxWin.Hide();
            }
            else
            {
                SpacerNET.pfxWin.Show();
                SpacerNET.pfxWin.LoadAllPfx();
            }
        }

        private void toolStripButtonErrorReport_Click(object sender, EventArgs e)
        {
            if (SpacerNET.errorForm.Visible)
            {
                SpacerNET.errorForm.Hide();
            }
            else
            {
                SpacerNET.errorForm.Show();
            }
        }

        private void toolStripButtonCatalog_Click(object sender, EventArgs e)
        {
            if (SpacerNET.vobCatForm.Visible)
            {
                SpacerNET.vobCatForm.Hide();
            }
            else
            {
                SpacerNET.vobCatForm.Show();
            }
        }

        private void toolStripButtonUV_Click(object sender, EventArgs e)
        {
            if (SpacerNET.uvForm.Visible)
            {
                SpacerNET.uvForm.Hide();
            }
            else
            {
                SpacerNET.uvForm.Show();
            }
        }

        [DllExport]
        public static void CallUIAction(int value)
        {
            SpacerNetInterfaceAction actionType = (SpacerNetInterfaceAction)value;

            switch (actionType)
            {
                case SpacerNetInterfaceAction.SPACER_UI_ACTION_OPEN_ZEN:
                    {
                        SpacerNET.form.openZENToolStripMenuItem_Click(null, EventArgs.Empty);
                        break;
                    }
                case SpacerNetInterfaceAction.SPACER_UI_ACTION_OPEN_MESH:
                    {
                        SpacerNET.form.toolStripMenuItem1_Click(null, EventArgs.Empty);
                        break;
                    }
            }
        }

        private void stopRainToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Imports.Extern_ChangeRain((int)SpacerRainType.SPACER_RAIN_TYPE_STOP);
        }

        private void startRainsmoothlyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Imports.Stack_PushString("holdTime");
            Imports.Extern_SetSetting(0);
            Imports.Extern_FreezeTime(0);

            Imports.Extern_ChangeRain((int)SpacerRainType.SPACER_RAIN_TYPE_SMOOTH);
        }

        private void startRainfullyToolStripMenuItem_Click(object sender, EventArgs e)
        {

            Imports.Stack_PushString("holdTime");
            Imports.Extern_SetSetting(0);
            Imports.Extern_FreezeTime(0);

            Imports.Extern_ChangeRain((int)SpacerRainType.SPACER_RAIN_TYPE_FULL);
        }

        private void toolStripButtonMaterial_CheckedChanged(object sender, EventArgs e)
        {
            SpacerNET.objTreeWin.labelPolySelectionActive.Text = Localizator.Get("LABEL_POLYS_SELECT_ACTIVE");
            SpacerNET.objTreeWin.labelPolySelectionActive.Visible = toolStripButtonMaterial.Checked;
            SpacerNET.objTreeWin.tabControlObjectList.Enabled = !toolStripButtonMaterial.Checked;
        }

        private void toolStripTop_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {

        }

        private void toolStripButtonAxis_Click(object sender, EventArgs e)
        {

            if (Imports.Extern_IsWorldLoaded() == 0 || currentWorldName.Length == 0)
            {
                return;
            }

            ToolStripButton item = sender as ToolStripButton;


            item.Checked = !item.Checked;

            Imports.Stack_PushString("showAxisSystem");
            Imports.Extern_SetSetting(Convert.ToInt32(item.Checked));
        }
    }
}
