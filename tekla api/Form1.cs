using System;
using System.Windows.Forms;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;

namespace tekla_api
{
    public partial class Form1 : Form
    {
        private Beam mainBeam;
        private Beam secBeam;

        private ShearPlateParams param = new ShearPlateParams();
        private ShearPlateConnectionBuilder builder;

        public Form1()
        {
            InitializeComponent();
            builder = new ShearPlateConnectionBuilder(param);
        }

        private void btnPickBeams_Click(object sender, EventArgs e)
        {
            Model model = new Model();

            if (!model.GetConnectionStatus())
            {
                MessageBox.Show("未连接到 Tekla，请检查 Tekla 是否已打开模型！");
                return;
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
                    return;
                }

                secBeam = picker.PickObject(
                    Picker.PickObjectEnum.PICK_ONE_PART,
                    "请选择【次梁】"
                ) as Beam;

                if (secBeam == null)
                {
                    MessageBox.Show("拾取到的不是梁对象，请重新操作！（次梁）");
                    return;
                }

                MessageBox.Show(
                    "✅ 两根梁拾取成功！\n\n" +
                    $"【主梁】截面: {mainBeam.Profile.ProfileString}\n" +
                    $"【次梁】截面: {secBeam.Profile.ProfileString}\n\n" +
                    "下一步点击【一键生成节点】。"
                );
            }
            catch (Exception ex)
            {
                MessageBox.Show("已取消拾取或拾取失败：\n" + ex.Message);
            }
        }

        private void btnCreateParamConnection_Click(object sender, EventArgs e)
        {
            if (mainBeam == null || secBeam == null)
            {
                MessageBox.Show("请先点击【拾取两根梁】按钮，选中主梁和次梁！");
                return;
            }

            try
            {
                builder.Create(mainBeam, secBeam);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "❌ 参数化节点创建失败\n" +
                    $"异常类型: {ex.GetType().Name}\n" +
                    $"错误信息: {ex.Message}"
                );
            }
        }
    }
}
