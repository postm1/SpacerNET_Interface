using SpacerUnion.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace SpacerUnion.Windows
{
    public partial class VobCatalogPropsForm : Form
    {
        public string confType;
        public bool clearText;

        public VobCatalogPropsForm()
        {
            InitializeComponent();

            clearText = false;
            confType = String.Empty;
        }

        public void UpdateLang()
        {
            checkBoxDynColl.Text = Localizator.Get("checkBoxDynStat");
            checkBoxStatic.Text = Localizator.Get("checkBoxStaStat");
            checkBoxIsStaticVob.Text = Localizator.Get("WIN_VOBCATALOG_IS_STATIC_VOB");

            
        }

        private void buttonConfirmYes_Click(object sender, EventArgs e)
        {
            bool dynColl = checkBoxDynColl.Checked;
            bool statColl = checkBoxStatic.Checked;
            bool isStaticVob = checkBoxIsStaticVob.Checked;

            // visualAniMode/visualAniModeStrength exist only in G2; on G1 keep 0
            int aniMode = 0;
            float aniModeStrength = 0f;

            if (Imports.Extern_IsGothic_1() != 1)
            {
                aniMode = comboBoxVisualAniMode.SelectedIndex;

                if (aniMode < 0) aniMode = 0;

                string strengthText = textBoxVisualAniModeStrength.Text.Trim();

                if (strengthText.Length > 0 && !float.TryParse(strengthText, NumberStyles.Float, CultureInfo.InvariantCulture, out aniModeStrength))
                {
                    MessageBox.Show(Localizator.Get("WIN_VOBCATALOG_BAD_FLOAT"));
                    return;
                }
            }

            if (confType == "VOBCATALOG_ADD_NEW")
            {
                string text = textBoxValueEnter.Text.Trim();

                if (text.Contains(";"))
                {
                    MessageBox.Show(Localizator.Get("WIN_VOBCATALOG_BAD_SYMBOL"));
                    return;
                }

               

                SpacerNET.vobCatForm.NewItem(text, dynColl, statColl, isStaticVob, aniMode, aniModeStrength);
            }
            else if (confType == "VOBCATALOG_CHANGE_ELEMENT")
            {
                string text = textBoxValueEnter.Text.Trim();

                if (text.Contains(";"))
                {
                    MessageBox.Show(Localizator.Get("WIN_VOBCATALOG_BAD_SYMBOL"));
                    return;
                }

    

                SpacerNET.vobCatForm.ChangeItem(text, dynColl, statColl, isStaticVob, aniMode, aniModeStrength);
            }
            this.Hide();
        }

        private void buttonConfirmNo_Click(object sender, EventArgs e)
        {
            this.Hide();
        }

        private void VobCatalogPropsForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            this.Hide();
            e.Cancel = true;
        }

        private void VobCatalogPropsForm_Shown(object sender, EventArgs e)
        {
            this.textBoxValueEnter.Focus();

            bool g1 = Imports.Extern_IsGothic_1() == 1;

            labelVisualAniMode.Visible = !g1;
            comboBoxVisualAniMode.Visible = !g1;
            labelVisualAniModeStrength.Visible = !g1;
            textBoxVisualAniModeStrength.Visible = !g1;

            if (clearText)
            {
                this.textBoxValueEnter.Clear();
                comboBoxVisualAniMode.SelectedIndex = 0;
                textBoxVisualAniModeStrength.Text = "0";
            }
        }

        private void buttonOpenFile_Click(object sender, EventArgs e)
        {
            OpenFileDialog openFileDialogFileName = new OpenFileDialog();

            openFileDialogFileName.Filter = Constants.FILE_FILTER_ALL;


            Imports.Stack_PushString("vobResPath");
            Imports.Extern_GetSettingStr();
            string path = Utils.FixPath(Imports.Stack_PeekString());

            //MessageBox.Show(path);

            try
            {
                openFileDialogFileName.InitialDirectory = Utils.GetInitialDirectory(path);
            }
            catch
            {
                MessageBox.Show("Wrong path! " + path);
                return;
            }

            openFileDialogFileName.RestoreDirectory = true;

            if (openFileDialogFileName.ShowDialog(this) == DialogResult.OK)
            {
                Imports.Stack_PushString(Utils.FixPath(Path.GetDirectoryName(openFileDialogFileName.FileName)));
                Imports.Stack_PushString("vobResPath");
                Imports.Extern_SetSettingStr();

                string fileName = openFileDialogFileName.SafeFileName;

                textBoxValueEnter.Text = fileName.ToUpper();
            }
        }
    }
}
