using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;

namespace tekla_api
{
    public partial class Form1 : Form
    {
        private Beam mainBeam;
        private Beam secBeam;
        private readonly ShearPlateParams param = new ShearPlateParams();

        private readonly Dictionary<string, NumericUpDown> parameterInputs =
            new Dictionary<string, NumericUpDown>();
        private readonly NodeTemplateDefinition currentTemplate;
        private readonly List<NodeRuleDefinition> currentRules;
        private readonly NodeCatalogDefinition nodeCatalog;
        private readonly PropertyEnumerationCatalog propertyEnumerations;
        private Label activeTemplateLabel;

        public Form1()
        {
            InitializeComponent();
            currentTemplate = NodeTemplateLoader.Load("shear_plate");
            currentRules = NodeRulePackLoader.LoadRules(currentTemplate.RulePacks);
            nodeCatalog = NodeCatalogLoader.LoadNodeCatalog();
            propertyEnumerations = NodeCatalogLoader.LoadPropertyEnumerations();
            InitializeWorkbench();
        }

        private void InitializeWorkbench()
        {
            Controls.Clear();
            Text = "Tekla 节点开发工作台 V1.6";
            MinimumSize = new Size(920, 590);
            ClientSize = new Size(1040, 650);
            Font = new Font("Microsoft YaHei UI", 9F);

            SplitContainer layout = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterDistance = 240,
                IsSplitterFixed = false
            };

            layout.Panel1.Padding = new Padding(12);
            layout.Panel2.Padding = new Padding(12);
            Controls.Add(layout);

            Label catalogTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Text = "节点模板",
                Font = new Font(Font, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            ListBox templateList = new ListBox
            {
                Dock = DockStyle.Top,
                Height = 58,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle
            };
            templateList.Items.Add(currentTemplate.DisplayName);
            templateList.SelectedIndex = 0;

            Label templateState = new Label
            {
                Dock = DockStyle.Top,
                Height = 54,
                Padding = new Padding(0, 12, 0, 0),
                ForeColor = System.Drawing.Color.FromArgb(70, 70, 70),
                Text = "状态：已发布到 Tekla 2026\r\n模板版本：" + currentTemplate.Version
            };

            layout.Panel1.Controls.Add(templateState);
            layout.Panel1.Controls.Add(templateList);
            layout.Panel1.Controls.Add(catalogTitle);

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            layout.Panel2.Controls.Add(root);

            activeTemplateLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = currentTemplate.DisplayName,
                Font = new Font(Font.FontFamily, 12F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            root.Controls.Add(activeTemplateLabel, 0, 0);

            TabControl tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(CreateParametersPage());
            tabs.TabPages.Add(CreateBuildingBlocksPage());
            tabs.TabPages.Add(CreateConstructionBindingsPage());
            tabs.TabPages.Add(CreateRulesPage());
            tabs.TabPages.Add(CreateSemanticReferencesPage());
            tabs.TabPages.Add(CreateCatalogPage());
            tabs.TabPages.Add(CreatePublishingPage());
            root.Controls.Add(tabs, 0, 1);

            FlowLayoutPanel commands = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 12, 0, 0)
            };

            Button createButton = new Button
            {
                Text = "在 Tekla 中创建节点",
                AutoSize = true,
                Height = 30,
                Padding = new Padding(10, 0, 10, 0)
            };
            createButton.Click += btnCreateParamConnection_Click;

            Button resetButton = new Button
            {
                Text = "恢复默认参数",
                AutoSize = true,
                Height = 30,
                Padding = new Padding(10, 0, 10, 0)
            };
            resetButton.Click += ResetParameters_Click;

            commands.Controls.Add(createButton);
            commands.Controls.Add(resetButton);
            root.Controls.Add(commands, 0, 2);
        }

        private TabPage CreateParametersPage()
        {
            TabPage page = new TabPage("节点参数") { Padding = new Padding(16) };
            TableLayoutPanel table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = currentTemplate.Parameters.Count
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            for (int row = 0; row < currentTemplate.Parameters.Count; row++)
            {
                NodeParameterDefinition definition = currentTemplate.Parameters[row];
                parameterInputs[definition.Id] = AddNumericRow(table, row, definition);
            }

            page.Controls.Add(table);
            return page;
        }

        private TabPage CreateBuildingBlocksPage()
        {
            TabPage page = new TabPage("建模模块") { Padding = new Padding(16) };
            ListView moduleList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            moduleList.Columns.Add("模块", 230);
            moduleList.Columns.Add("状态", 120);

            foreach (NodeBuildingBlockDefinition block in currentTemplate.BuildingBlocks)
            {
                ListViewItem item = new ListViewItem(block.DisplayName);
                item.SubItems.Add(block.Implemented ? "已实现" : "待开发");
                moduleList.Items.Add(item);
            }

            page.Controls.Add(moduleList);
            return page;
        }

        private TabPage CreateConstructionBindingsPage()
        {
            TabPage page = new TabPage("\u6784\u4ef6\u7ed1\u5b9a") { Padding = new Padding(16) };
            ListView bindingList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                GridLines = true,
                ShowItemToolTips = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            bindingList.Columns.Add("\u6784\u5efa\u52a8\u4f5c", 135);
            bindingList.Columns.Add("\u8f93\u51fa\u5bf9\u8c61", 155);
            bindingList.Columns.Add("\u8f93\u5165\u5bf9\u8c61", 210);
            bindingList.Columns.Add("\u4f4d\u7f6e\u5f15\u7528", 290);
            bindingList.Columns.Add("\u89c4\u5219\u7f16\u53f7", 170);
            bindingList.Columns.Add("\u72b6\u6001", 150);

            foreach (NodeConstructionBindingDefinition binding in currentTemplate.ConstructionBindings)
            {
                ListViewItem item = new ListViewItem(binding.DisplayName);
                item.SubItems.Add(binding.Output);
                item.SubItems.Add(string.Join(" + ", binding.Inputs));
                item.SubItems.Add(string.Join(", ", binding.References));
                item.SubItems.Add(string.Join(", ", binding.RuleIds));
                item.SubItems.Add(binding.Status);
                item.ToolTipText = binding.Action + " / " + binding.Id;
                bindingList.Items.Add(item);
            }

            page.Controls.Add(bindingList);
            return page;
        }

        private TabPage CreateRulesPage()
        {
            TabPage page = new TabPage("\u7ed1\u5b9a\u89c4\u5219") { Padding = new Padding(16) };
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Label hint = new Label
            {
                Dock = DockStyle.Fill,
                Text = "\u6b64\u5904\u5c55\u793a\u5f53\u524d\u8282\u70b9\u5df2\u52a0\u8f7d\u7684\u89c4\u5219\u5305\uff0c\u53ea\u6709\u201c\u5df2\u9a8c\u8bc1\u201d\u7684\u89c4\u5219\u624d\u80fd\u4f5c\u4e3a\u81ea\u52a8\u5efa\u6a21\u4f9d\u636e\u3002",
                ForeColor = System.Drawing.Color.FromArgb(70, 70, 70),
                TextAlign = ContentAlignment.MiddleLeft
            };

            ListView ruleList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                GridLines = true,
                ShowItemToolTips = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            ruleList.Columns.Add("\u7f16\u53f7", 120);
            ruleList.Columns.Add("\u89c4\u5219\u540d\u79f0", 165);
            ruleList.Columns.Add("\u72b6\u6001", 90);
            ruleList.Columns.Add("\u6765\u6e90", 210);
            ruleList.Columns.Add("\u5f85\u5ba1\u67e5\u8bf4\u660e", 360);

            foreach (NodeRuleDefinition rule in currentRules)
            {
                ListViewItem item = new ListViewItem(rule.Id);
                item.SubItems.Add(rule.DisplayName);
                item.SubItems.Add(rule.Status);
                item.SubItems.Add(rule.Source);
                item.SubItems.Add(rule.ReviewNote);
                item.ToolTipText = rule.Rule;
                item.Tag = rule;
                ruleList.Items.Add(item);
            }

            ruleList.SelectedIndexChanged += delegate
            {
                if (ruleList.SelectedItems.Count == 1)
                {
                    NodeRuleDefinition selectedRule =
                        (NodeRuleDefinition)ruleList.SelectedItems[0].Tag;
                    hint.Text = selectedRule.Rule;
                }
            };

            layout.Controls.Add(hint, 0, 0);
            layout.Controls.Add(ruleList, 0, 1);
            page.Controls.Add(layout);
            return page;
        }

        private TabPage CreateSemanticReferencesPage()
        {
            TabPage page = new TabPage("\u8bed\u4e49\u5f15\u7528") { Padding = new Padding(16) };
            ListView referenceList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            referenceList.Columns.Add("\u5f15\u7528\u6807\u8bc6", 210);
            referenceList.Columns.Add("\u5de5\u7a0b\u542b\u4e49", 165);
            referenceList.Columns.Add("\u7c7b\u578b", 70);
            referenceList.Columns.Add("\u6765\u6e90", 225);
            referenceList.Columns.Add("\u72b6\u6001", 120);
            referenceList.Columns.Add("\u5f85\u5ba1\u67e5\u8bf4\u660e", 300);

            foreach (NodeSemanticReferenceDefinition reference in currentTemplate.SemanticReferences)
            {
                ListViewItem item = new ListViewItem(reference.Id);
                item.SubItems.Add(reference.DisplayName);
                item.SubItems.Add(reference.ReferenceType);
                item.SubItems.Add(reference.Source);
                item.SubItems.Add(reference.Status);
                item.SubItems.Add(reference.ReviewNote);
                referenceList.Items.Add(item);
            }

            page.Controls.Add(referenceList);
            return page;
        }

        private TabPage CreateCatalogPage()
        {
            TabPage page = new TabPage("\u6a21\u677f\u4e0e\u5c5e\u6027\u5e93") { Padding = new Padding(8) };
            TabControl catalogTabs = new TabControl { Dock = DockStyle.Fill };

            TabPage templatePage = new TabPage("\u8282\u70b9\u76ee\u5f55") { Padding = new Padding(12) };
            ListView templateList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            templateList.Columns.Add("\u5927\u7c7b", 110);
            templateList.Columns.Add("\u8282\u70b9\u6a21\u677f", 180);
            templateList.Columns.Add("\u8fde\u63a5\u7c7b\u578b", 90);
            templateList.Columns.Add("\u5b9e\u73b0\u72b6\u6001", 105);
            templateList.Columns.Add("\u8bf4\u660e", 380);

            foreach (NodeCatalogItemDefinition node in nodeCatalog.Items)
            {
                ListViewItem item = new ListViewItem(node.Category);
                item.SubItems.Add(node.DisplayName);
                item.SubItems.Add(node.ConnectionType);
                item.SubItems.Add(node.Status);
                item.SubItems.Add(node.Note);
                templateList.Items.Add(item);
            }
            templatePage.Controls.Add(templateList);

            TabPage propertyPage = new TabPage("\u5c5e\u6027\u679a\u4e3e") { Padding = new Padding(12) };
            ListView propertyList = new ListView
            {
                Dock = DockStyle.Fill,
                View = System.Windows.Forms.View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            propertyList.Columns.Add("\u5c5e\u6027", 165);
            propertyList.Columns.Add("\u9002\u7528\u5bf9\u8c61", 120);
            propertyList.Columns.Add("\u72b6\u6001", 150);
            propertyList.Columns.Add("\u53ef\u9009\u503c", 500);

            foreach (PropertyEnumerationDefinition enumeration in propertyEnumerations.Enumerations)
            {
                ListViewItem item = new ListViewItem(enumeration.DisplayName);
                item.SubItems.Add(enumeration.AppliesTo);
                item.SubItems.Add(enumeration.Status);
                item.SubItems.Add(string.Join(", ", enumeration.Values));
                propertyList.Items.Add(item);
            }
            propertyPage.Controls.Add(propertyList);

            catalogTabs.TabPages.Add(templatePage);
            catalogTabs.TabPages.Add(propertyPage);
            page.Controls.Add(catalogTabs);
            return page;
        }

        private TabPage CreatePublishingPage()
        {
            TabPage page = new TabPage("发布与测试") { Padding = new Padding(16) };
            Label details = new Label
            {
                Dock = DockStyle.Top,
                Height = 110,
                Text = "发布目标：Tekla Structures 2026\r\n" +
                       "节点组件：" + currentTemplate.TeklaPluginName + "\r\n" +
                       "输入对象：" + string.Join("、", currentTemplate.Inputs.ConvertAll(x => x.DisplayName)) + "\r\n" +
                       "编辑方式：双击 Tekla 中的节点整体",
                Font = new Font(Font.FontFamily, 10F),
                ForeColor = System.Drawing.Color.FromArgb(65, 65, 65)
            };
            page.Controls.Add(details);
            return page;
        }

        private NumericUpDown AddNumericRow(
            TableLayoutPanel table,
            int row,
            NodeParameterDefinition definition)
        {
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            Label fieldLabel = new Label
            {
                Text = definition.DisplayName,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            NumericUpDown input = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = definition.Minimum,
                Maximum = definition.Maximum,
                Value = definition.DefaultValue,
                DecimalPlaces = definition.DecimalPlaces,
                Increment = definition.Increment,
                TextAlign = HorizontalAlignment.Right,
                Margin = new Padding(0, 5, 0, 5)
            };

            Label unit = new Label
            {
                Text = definition.Unit,
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = System.Drawing.Color.FromArgb(95, 95, 95)
            };

            table.Controls.Add(fieldLabel, 0, row);
            table.Controls.Add(input, 1, row);
            table.Controls.Add(unit, 2, row);
            return input;
        }

        private void ResetParameters_Click(object sender, EventArgs e)
        {
            foreach (NodeParameterDefinition definition in currentTemplate.Parameters)
            {
                parameterInputs[definition.Id].Value = definition.DefaultValue;
            }
        }

        private void ApplyEditorValuesToParameters()
        {
            param.PlateThickness = GetParameterValue("plate_thickness");
            param.ErectionGap = GetParameterValue("erection_gap");
            param.TaperLength = GetParameterValue("taper_length");
            param.BoltSize = GetParameterValue("bolt_size");
            param.BoltColumnCount = (int)GetParameterValue("bolt_columns");
            param.MinBoltRowCount = (int)GetParameterValue("bolt_rows");
            param.MaxBoltRowCount = (int)GetParameterValue("bolt_rows");
            param.PreferredBoltRowCount = (int)GetParameterValue("bolt_rows");
            param.ForceBoltRowCount = true;
            param.WeldSize = GetParameterValue("weld_size");
        }

        private double GetParameterValue(string parameterId)
        {
            return (double)parameterInputs[parameterId].Value;
        }

        private bool TryPickBeams()
        {
            Model model = new Model();

            if (!model.GetConnectionStatus())
            {
                MessageBox.Show("未连接到 Tekla，请确认 Tekla Structures 已启动！");
                return false;
            }

            ModelInfo info = model.GetInfo();

            if (info == null || string.IsNullOrWhiteSpace(info.ModelName))
            {
                MessageBox.Show("Tekla 已启动，但当前没有打开任何模型！");
                return false;
            }

            Picker picker = new Picker();

            try
            {
                mainBeam = picker.PickObject(
                    Picker.PickObjectEnum.PICK_ONE_PART,
                    "请选择【主梁】"
                ) as Beam;

                if (mainBeam == null)
                {
                    MessageBox.Show("拾取到的不是梁对象，请重新操作！（主梁）");
                    return false;
                }

                secBeam = picker.PickObject(
                    Picker.PickObjectEnum.PICK_ONE_PART,
                    "请选择【次梁】"
                ) as Beam;

                if (secBeam == null)
                {
                    MessageBox.Show("拾取到的不是梁对象，请重新操作！（次梁）");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("已取消拾取或拾取失败：\n" + ex.Message);
                return false;
            }
        }

        private void btnCreateParamConnection_Click(object sender, EventArgs e)
        {
            ApplyEditorValuesToParameters();

            if (!TryPickBeams())
            {
                return;
            }

            try
            {
                ComponentInput input = new ComponentInput();
                input.AddInputObject(mainBeam);
                input.AddInputObject(secBeam);

                Component component = new Component(input)
                {
                    Name = currentTemplate.TeklaPluginName,
                    Number = BaseComponent.PLUGIN_OBJECT_NUMBER
                };

                SetTemplateAttributes(component);

                if (!component.Insert())
                {
                    throw new Exception("Tekla 未能插入 ShearPlatePlugin 组件实例。");
                }

                Model model = new Model();
                model.CommitChanges("创建梁梁铰接参数化节点");

                new Tekla.Structures.Model.UI.ModelObjectSelector()
                    .Select(new ArrayList { component });

                MessageBox.Show("节点创建成功。双击节点整体即可编辑参数。", "Tekla 节点开发工作台");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "参数化节点创建失败\n" +
                    $"异常类型: {ex.GetType().Name}\n" +
                    $"错误信息: {ex.Message}"
                );
            }
        }

        private void SetTemplateAttributes(Component component)
        {
            foreach (NodeParameterDefinition definition in currentTemplate.Parameters)
            {
                double value = GetParameterValue(definition.Id);

                if (definition.ValueType == "integer")
                {
                    component.SetAttribute(definition.TeklaAttribute, (int)value);
                }
                else
                {
                    component.SetAttribute(definition.TeklaAttribute, value);
                }
            }
        }
    }
}
