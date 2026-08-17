using System;
using System.Collections.Generic;
using System.IO;
using Tekla.Structures;
using Tekla.Structures.Model;
using Tekla.Structures.Model.Operations;
using Tekla.Structures.Model.UI;
using Tekla.Structures.Plugins;
using NodeBuilder = tekla_api.ShearPlateConnectionBuilder;
using NodeParams = tekla_api.ShearPlateParams;

namespace ShearPlatePlugin
{
    public class ShearPlatePluginData
    {
        [StructuresField("plate_thickness")]
        public double PlateThickness = 10.0;

        [StructuresField("erection_gap")]
        public double ErectionGap = 15.0;

        [StructuresField("taper_length")]
        public double TaperLength = 100.0;

        [StructuresField("bolt_size")]
        public double BoltSize = 20.0;

        [StructuresField("bolt_columns")]
        public int BoltColumns = 2;

        [StructuresField("bolt_rows")]
        public int BoltRows = 3;

        [StructuresField("weld_size")]
        public double WeldSize = 6.0;
    }

    [Plugin("ShearPlatePlugin")]
    [PluginUserInterface(UserInterfaceDefinitions.InpDialog)]
    [InputObjectDependency(PluginBase.InputObjectDependency.GEOMETRICALLY_DEPENDENT)]
    public class ShearPlatePlugin : PluginBase
    {
        private readonly ShearPlatePluginData data;

        public ShearPlatePlugin(ShearPlatePluginData data)
        {
            this.data = data;
        }

        public override List<InputDefinition> DefineInput()
        {
            Picker picker = new Picker();

            Beam mainBeam = picker.PickObject(
                Picker.PickObjectEnum.PICK_ONE_PART,
                "请选择【主梁】"
            ) as Beam;

            if (mainBeam == null)
                throw new Exception("拾取到的主构件不是梁对象。");

            Beam secBeam = picker.PickObject(
                Picker.PickObjectEnum.PICK_ONE_PART,
                "请选择【次梁】"
            ) as Beam;

            if (secBeam == null)
                throw new Exception("拾取到的次构件不是梁对象。");

            return new List<InputDefinition>
            {
                new InputDefinition(mainBeam.Identifier),
                new InputDefinition(secBeam.Identifier)
            };
        }

        public override bool Run(List<InputDefinition> input)
        {
            try
            {
                if (input == null || input.Count != 2)
                    throw new Exception("节点需要主梁、次梁两个输入对象。");

                Model model = new Model();

                Beam mainBeam = model.SelectModelObject(
                    (Identifier)input[0].GetInput()
                ) as Beam;
                Beam secBeam = model.SelectModelObject(
                    (Identifier)input[1].GetInput()
                ) as Beam;

                if (mainBeam == null || secBeam == null)
                    throw new Exception("主梁或次梁不是有效的 Beam 对象。");

                NodeParams parameters = CreateParameters();
                NodeBuilder builder = new NodeBuilder(parameters);
                builder.Create(mainBeam, secBeam);

                return true;
            }
            catch (Exception ex)
            {
                WriteErrorLog(ex);
                Operation.DisplayPrompt("梁梁铰接节点创建失败：" + ex.Message);
                return false;
            }
        }

        private NodeParams CreateParameters()
        {
            NodeParams parameters = new NodeParams
            {
                ShowDebugMessage = false,
                SelectCreatedObjects = false,
                NodeToolMarkValue = "SHEAR_PLATE_PLUGIN_V1",
                ReplaceExistingNodeForSameInputs = false,
                CommitModelChanges = false
            };

            parameters.PlateThickness = PositiveOrDefault(data.PlateThickness, parameters.PlateThickness);
            parameters.ErectionGap = PositiveOrDefault(data.ErectionGap, parameters.ErectionGap);
            parameters.TaperLength = PositiveOrDefault(data.TaperLength, parameters.TaperLength);
            parameters.BoltSize = PositiveOrDefault(data.BoltSize, parameters.BoltSize);
            parameters.BoltColumnCount = PositiveOrDefault(data.BoltColumns, parameters.BoltColumnCount);

            int boltRows = PositiveOrDefault(data.BoltRows, parameters.PreferredBoltRowCount);
            if (boltRows > 0)
            {
                parameters.MinBoltRowCount = boltRows;
                parameters.MaxBoltRowCount = boltRows;
                parameters.PreferredBoltRowCount = boltRows;
                parameters.ForceBoltRowCount = true;
            }

            parameters.WeldSize = PositiveOrDefault(data.WeldSize, parameters.WeldSize);

            return parameters;
        }

        private static double PositiveOrDefault(double value, double defaultValue)
        {
            return value > 0.0 ? value : defaultValue;
        }

        private static int PositiveOrDefault(int value, int defaultValue)
        {
            return value > 0 ? value : defaultValue;
        }

        private static void WriteErrorLog(Exception ex)
        {
            try
            {
                string path = Path.Combine(Path.GetTempPath(), "ShearPlatePlugin.log");
                File.AppendAllText(
                    path,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine +
                    ex + Environment.NewLine +
                    new string('-', 80) + Environment.NewLine
                );
            }
            catch
            {
                // 日志失败不能覆盖原始建模异常。
            }
        }

        public static class UserInterfaceDefinitions
        {
            // PluginUserInterface 需要编译期常量；内容与同目录 .inp 文件保持一致。
            public const string InpDialog =
                "page(\"Tekla Structures\", \"\")\n" +
                "{\n" +
                "  plugin(1, ShearPlatePlugin)\n" +
                "  {\n" +
                "    tab_page(\"参数\", \"一体连接板\", 1)\n" +
                "    {\n" +
                "      parameter(\"节点板厚\", \"plate_thickness\", distance, number, 5)\n" +
                "      parameter(\"安装间隙\", \"erection_gap\", distance, number, 6)\n" +
                "      parameter(\"渐变长度\", \"taper_length\", distance, number, 7)\n" +
                "      parameter(\"螺栓直径\", \"bolt_size\", distance, number, 8)\n" +
                "      parameter(\"螺栓列数\", \"bolt_columns\", integer, number, 9)\n" +
                "      parameter(\"螺栓行数\", \"bolt_rows\", integer, number, 10)\n" +
                "      parameter(\"焊缝尺寸\", \"weld_size\", distance, number, 11)\n" +
                "    }\n" +
                "  }\n" +
                "}\n";
        }
    }
}
