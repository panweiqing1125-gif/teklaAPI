using System;
using System.Collections;
using System.Windows.Forms;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;
using TeklaPoint = Tekla.Structures.Geometry3d.Point;
using System.Collections.Generic;

namespace tekla_api
{
    public class ShearPlateConnectionBuilder
    {
        private readonly ShearPlateParams param;

        private Beam mainBeam;
        private Beam secBeam;

        private ContourPlate integratedPlate;
        private List<BoltArray> connectionBoltGroups = new List<BoltArray>();
        private Weld connectionWeld;
        private Fitting secBeamFitting;

        public ShearPlateConnectionBuilder(ShearPlateParams param)
        {
            this.param = param;
        }

        public void Create(Beam mainBeam, Beam secBeam)
        {
            this.mainBeam = mainBeam;
            this.secBeam = secBeam;

            Model model = new Model();

            if (!model.GetConnectionStatus())
            {
                throw new Exception("未连接到 Tekla，请检查 Tekla 是否已打开模型。");
            }

            BeamData beamData = ReadBeamData();
            ConnectionGeometry geo = CalculateConnectionGeometry(beamData, param);

            ClearCurrentConnectionObjects();

            secBeamFitting = CreateSecBeamFittingByParams(geo);
            integratedPlate = CreateIntegratedPlateByParams(geo, param);
            connectionBoltGroups = CreateBoltsByParams(geo, param, integratedPlate);
            connectionWeld = CreateWeldByParams(integratedPlate, param);

            model.CommitChanges();

            ArrayList selectedObjects = new ArrayList();

            if (integratedPlate != null) selectedObjects.Add(integratedPlate);
            if (connectionBoltGroups != null)
            {
                foreach (BoltArray boltGroup in connectionBoltGroups)
                {
                    selectedObjects.Add(boltGroup);
                }
            }
            if (connectionWeld != null) selectedObjects.Add(connectionWeld);

            new Tekla.Structures.Model.UI.ModelObjectSelector().Select(selectedObjects);

            MessageBox.Show(
                "✅ 参数化节点创建完成！\n\n" +
                $"节点板厚: {param.PlateThickness:F0}mm\n" +
                $"板中心Y: {geo.PlateY:F1}\n" +
                $"板-腹板接触面Y: {geo.ContactY:F1}\n\n" +

                $"加劲段X范围: [{geo.X0:F1} ~ {geo.X1:F1}]\n" +
                $"连接段X范围: [{geo.X1:F1} ~ {geo.X2:F1}]\n\n" +

                $"加劲段Z范围: [{geo.ZStiffTop:F1} ~ {geo.ZStiffBottom:F1}]\n" +
                $"连接段Z范围: [{geo.ZConnTop:F1} ~ {geo.ZConnBottom:F1}]\n\n" +

                $"次梁切割端X: {geo.CutPlaneX:F1}\n" +
                $"螺栓: M{param.BoltSize:F0}  {param.BoltStandard}\n" +
                $"螺栓布置: {geo.BoltColumnCount}列 × {geo.BoltRowCount}行\n" +
                $"列距X: {param.BoltPitchX:F0}mm\n" +
                $"行距Z: {param.BoltPitchZ:F0}mm\n" +
                $"螺栓Z可用范围: [{geo.BoltTopLimitZ:F1} ~ {geo.BoltBottomLimitZ:F1}]\n" +
$"螺栓实际Z范围: [{geo.BoltTopZ:F1} ~ {geo.BoltBottomZ:F1}]\n" +
$"第一列X: {geo.FirstBoltX:F1}\n\n" +
                $"焊缝尺寸: {param.WeldSize:F0}mm"
            );
        }

        private BeamData ReadBeamData()
        {
            BeamData data = new BeamData();

            data.MainWebX = mainBeam.StartPoint.X;
            data.SecWebY = secBeam.StartPoint.Y;

            mainBeam.GetReportProperty("WIDTH", ref data.MainBeamWidth);
            if (data.MainBeamWidth <= 0) data.MainBeamWidth = 200;

            mainBeam.GetReportProperty("HEIGHT", ref data.MainBeamHeight);
            if (data.MainBeamHeight <= 0) data.MainBeamHeight = 400;

            mainBeam.GetReportProperty("WEB_THICKNESS", ref data.MainWebThickness);
            if (data.MainWebThickness <= 0) data.MainWebThickness = 8;

            mainBeam.GetReportProperty("FLANGE_THICKNESS", ref data.MainFlangeThickness);
            if (data.MainFlangeThickness <= 0) data.MainFlangeThickness = 13;

            secBeam.GetReportProperty("HEIGHT", ref data.SecBeamHeight);
            if (data.SecBeamHeight <= 0) data.SecBeamHeight = 400;

            secBeam.GetReportProperty("WEB_THICKNESS", ref data.SecWebThickness);
            if (data.SecWebThickness <= 0) data.SecWebThickness = 8;

            secBeam.GetReportProperty("FLANGE_THICKNESS", ref data.SecFlangeThickness);
            if (data.SecFlangeThickness <= 0) data.SecFlangeThickness = 13;

            return data;
        }
        private int GetAutoBoltRowCount(double availableHeight, ShearPlateParams p)
        {
            int rowCount = (int)Math.Floor(availableHeight / p.BoltPitchZ) + 1;

            if (rowCount < p.MinBoltRowCount)
            {
                rowCount = p.MinBoltRowCount;
            }

            if (rowCount > p.MaxBoltRowCount)
            {
                rowCount = p.MaxBoltRowCount;
            }

            return rowCount;
        }


        private ConnectionGeometry CalculateConnectionGeometry(BeamData d, ShearPlateParams p)
        {
            ConnectionGeometry g = new ConnectionGeometry();

            g.PlateY = d.SecWebY + p.PlateSideSign * (d.SecWebThickness / 2.0 + p.PlateThickness / 2.0);
            g.ContactY = d.SecWebY + p.PlateSideSign * (d.SecWebThickness / 2.0);

            g.MainFlangeEdgeX = d.MainWebX + d.MainBeamWidth / 2.0;
            g.CutPlaneX = g.MainFlangeEdgeX + p.ErectionGap;

            g.ConnPlateHeight = d.SecBeamHeight - p.ConnectionPlateHeightReduction;

            double minConnHeight = 2.0 * p.BoltEdgeZ + p.BoltPitchZ;
            if (g.ConnPlateHeight < minConnHeight)
            {
                g.ConnPlateHeight = minConnHeight;
            }

            g.BoltColumnCount = p.BoltColumnCount;
            g.BoltRowCount = GetAutoBoltRowCount(g.ConnPlateHeight, p);

            double boltZoneLength =
                p.BoltEdgeX +
                (g.BoltColumnCount - 1) * p.BoltPitchX +
                p.BoltEdgeX;

            double plateProtrusion = (g.CutPlaneX - d.MainWebX) + boltZoneLength;

            g.X0 = d.MainWebX + d.MainWebThickness / 2.0;
            g.X1 = d.MainWebX + d.MainBeamWidth / 2.0 - p.MainStiffenerFlangeClearance;
            g.X2 = d.MainWebX + plateProtrusion;

            if (g.X1 >= g.X2 - 20.0)
            {
                g.X1 = d.MainWebX + d.MainBeamWidth / 2.0;
            }

            double stiffenerHeight = d.MainBeamHeight - 2.0 * d.MainFlangeThickness;
            g.ZStiffTop = -d.MainFlangeThickness;
            g.ZStiffBottom = g.ZStiffTop - stiffenerHeight;

            g.ZConnTop = -(d.SecBeamHeight / 2.0 - g.ConnPlateHeight / 2.0);
            g.ZConnBottom = g.ZConnTop - g.ConnPlateHeight;

            if (g.ZConnTop > g.ZStiffTop)
            {
                g.ZConnTop = g.ZStiffTop;
            }

            if (g.ZConnBottom < g.ZStiffBottom)
            {
                g.ZConnBottom = g.ZStiffBottom;
            }

            // 螺栓第一列X：以次梁切割端为基准
            g.FirstBoltX = g.CutPlaneX + p.BoltEdgeX;

            // =========================
            // 螺栓Z方向可用区域
            // =========================

            // 连接板连接段安全范围
            double plateTopLimitZ = g.ZConnTop - p.BoltEdgeZ;
            double plateBottomLimitZ = g.ZConnBottom + p.BoltEdgeZ;

            // 次梁腹板净高安全范围
            double secWebTopLimitZ = -d.SecFlangeThickness - p.BoltFlangeClearance;
            double secWebBottomLimitZ = -d.SecBeamHeight + d.SecFlangeThickness + p.BoltFlangeClearance;

            // 取交集
            g.BoltTopLimitZ = Math.Min(plateTopLimitZ, secWebTopLimitZ);
            g.BoltBottomLimitZ = Math.Max(plateBottomLimitZ, secWebBottomLimitZ);

            // 可用高度
            double boltAvailableHeight = g.BoltTopLimitZ - g.BoltBottomLimitZ;

            if (boltAvailableHeight <= 0)
            {
                throw new Exception("螺栓Z方向没有可用空间，请检查连接板高度或翼缘净距。");
            }

            // 自动行数：这里可以继续允许3行
            g.BoltRowCount = GetAutoBoltRowCount(boltAvailableHeight, p);
            g.BoltColumnCount = p.BoltColumnCount;

            // 螺栓组总高度
            double boltGroupHeight = (g.BoltRowCount - 1) * p.BoltPitchZ;

            // 可用区域中心
            double boltAreaMidZ = (g.BoltTopLimitZ + g.BoltBottomLimitZ) / 2.0;

            // 显式计算最上排、最下排
            g.BoltTopZ = boltAreaMidZ + boltGroupHeight / 2.0;
            g.BoltBottomZ = boltAreaMidZ - boltGroupHeight / 2.0;

            // 保险校验
            if (g.BoltTopZ > g.BoltTopLimitZ || g.BoltBottomZ < g.BoltBottomLimitZ)
            {
                throw new Exception(
                    "螺栓组超出可用区域，请检查 BoltPitchZ、BoltEdgeZ 或自动行数逻辑。"
                );
            }

            // 为了弹窗兼容，FirstBoltZ 表示最上排
            g.FirstBoltZ = g.BoltTopZ;
            g.LastBoltZ = g.BoltBottomZ;

            g.PlateMidZ = (g.ZConnTop + g.ZConnBottom) / 2.0;

            return g;


        }

        private void DeleteObjectIfExists(ModelObject obj)
        {
            if (obj == null) return;

            try
            {
                obj.Delete();
            }
            catch
            {
                // 对象可能已被手动删除，忽略
            }
        }

        private void ClearCurrentConnectionObjects()
        {
            if (connectionBoltGroups != null)
            {
                foreach (BoltArray boltGroup in connectionBoltGroups)
                {
                    DeleteObjectIfExists(boltGroup);
                }

                connectionBoltGroups.Clear();
            }

            DeleteObjectIfExists(connectionWeld);
            DeleteObjectIfExists(integratedPlate);
            DeleteObjectIfExists(secBeamFitting);

            connectionWeld = null;
            integratedPlate = null;
            secBeamFitting = null;
        }


        private Fitting CreateSecBeamFittingByParams(ConnectionGeometry g)
        {
            Plane cutPlane = new Plane();

            cutPlane.Origin = new TeklaPoint(g.CutPlaneX, secBeam.StartPoint.Y, secBeam.StartPoint.Z);
            cutPlane.AxisX = new Vector(0, 1, 0);
            cutPlane.AxisY = new Vector(0, 0, 1);

            Fitting fitting = new Fitting();
            fitting.Father = secBeam;
            fitting.Plane = cutPlane;

            if (!fitting.Insert())
            {
                throw new Exception("次梁端部 Fitting 插入失败。");
            }

            return fitting;
        }

        private ContourPlate CreateIntegratedPlateByParams(ConnectionGeometry g, ShearPlateParams p)
        {
            TeklaPoint p1 = new TeklaPoint(g.X0, g.PlateY, g.ZStiffTop);
            TeklaPoint p2 = new TeklaPoint(g.X1, g.PlateY, g.ZStiffTop);
            TeklaPoint p3 = new TeklaPoint(g.X1, g.PlateY, g.ZConnTop);
            TeklaPoint p4 = new TeklaPoint(g.X2, g.PlateY, g.ZConnTop);
            TeklaPoint p5 = new TeklaPoint(g.X2, g.PlateY, g.ZConnBottom);
            TeklaPoint p6 = new TeklaPoint(g.X1, g.PlateY, g.ZConnBottom);
            TeklaPoint p7 = new TeklaPoint(g.X1, g.PlateY, g.ZStiffBottom);
            TeklaPoint p8 = new TeklaPoint(g.X0, g.PlateY, g.ZStiffBottom);

            ContourPlate plate = new ContourPlate();

            Chamfer chamferP1 = new Chamfer(p.ChamferSize, p.ChamferSize, Chamfer.ChamferTypeEnum.CHAMFER_LINE);
            Chamfer chamferP8 = new Chamfer(p.ChamferSize, p.ChamferSize, Chamfer.ChamferTypeEnum.CHAMFER_LINE);

            plate.AddContourPoint(new ContourPoint(p1, chamferP1));
            plate.AddContourPoint(new ContourPoint(p2, null));
            plate.AddContourPoint(new ContourPoint(p3, null));
            plate.AddContourPoint(new ContourPoint(p4, null));
            plate.AddContourPoint(new ContourPoint(p5, null));
            plate.AddContourPoint(new ContourPoint(p6, null));
            plate.AddContourPoint(new ContourPoint(p7, null));
            plate.AddContourPoint(new ContourPoint(p8, chamferP8));

            plate.Profile.ProfileString = $"PL{p.PlateThickness:F0}";
            plate.Material.MaterialString = "Q235B";
            plate.Name = "一体式节点板";
            plate.Class = "3";

            plate.Position.Depth = Position.DepthEnum.MIDDLE;
            plate.Position.Plane = Position.PlaneEnum.MIDDLE;
            plate.Position.Rotation = Position.RotationEnum.FRONT;

            if (!plate.Insert())
            {
                throw new Exception("一体式节点板 Insert() 失败。");
            }

            return plate;
        }

        private List<BoltArray> CreateBoltsByParams(ConnectionGeometry g, ShearPlateParams p, ContourPlate plate)
        {
            List<BoltArray> boltGroups = new List<BoltArray>();

            for (int row = 0; row < g.BoltRowCount; row++)
            {
                // 明确指定每一行的全局 Z 坐标
                double rowZ = g.BoltTopZ - row * p.BoltPitchZ;

                TeklaPoint firstPos = new TeklaPoint(g.FirstBoltX, g.PlateY, rowZ);
                TeklaPoint secondPos = new TeklaPoint(g.FirstBoltX + p.BoltPitchX, g.PlateY, rowZ);

                BoltArray bolts = new BoltArray();

                bolts.PartToBoltTo = plate;
                bolts.PartToBeBolted = secBeam;

                bolts.FirstPosition = firstPos;
                bolts.SecondPosition = secondPos;

                bolts.BoltSize = p.BoltSize;
                bolts.BoltStandard = p.BoltStandard;
                bolts.Tolerance = p.BoltTolerance;

                bolts.BoltType = BoltGroup.BoltTypeEnum.BOLT_TYPE_SITE;
                bolts.ThreadInMaterial = BoltGroup.BoltThreadInMaterialEnum.THREAD_IN_MATERIAL_NO;

                bolts.CutLength = 100;

                bolts.Position.Depth = Position.DepthEnum.MIDDLE;
                bolts.Position.Plane = Position.PlaneEnum.MIDDLE;
                bolts.Position.Rotation = Position.RotationEnum.BELOW;

                bolts.Bolt = true;

                bolts.Washer1 = true;
                bolts.Washer2 = true;
                bolts.Washer3 = false;

                bolts.Nut1 = true;
                bolts.Nut2 = false;

                bolts.Hole1 = true;
                bolts.Hole2 = true;
                bolts.Hole3 = false;
                bolts.Hole4 = false;
                bolts.Hole5 = false;

                // X方向：控制列数
                for (int col = 0; col < g.BoltColumnCount - 1; col++)
                {
                    bolts.AddBoltDistX(p.BoltPitchX);
                }

                // Y方向：必须给一个距离，否则 Tekla 可能认为 BoltArray 不完整。
                // 这里用 0 表示单行，不再让 Tekla 生成竖向阵列。
                bolts.AddBoltDistY(0.0);

                if (!bolts.Insert())
                {
                    throw new Exception(
                        $"第 {row + 1} 行螺栓组 Insert() 失败。\n" +
                        $"rowZ = {rowZ:F1}\n" +
                        $"FirstPosition = ({firstPos.X:F1}, {firstPos.Y:F1}, {firstPos.Z:F1})\n" +
                        $"SecondPosition = ({secondPos.X:F1}, {secondPos.Y:F1}, {secondPos.Z:F1})"
                    );
                }

                boltGroups.Add(bolts);
            }

            return boltGroups;
        }


        private Weld CreateWeldByParams(ContourPlate plate, ShearPlateParams p)
        {
            Weld weld = new Weld();

            weld.MainObject = mainBeam;
            weld.SecondaryObject = plate;

            weld.TypeAbove = BaseWeld.WeldTypeEnum.WELD_TYPE_FILLET;
            weld.SizeAbove = p.WeldSize;

            weld.AroundWeld = false;
            weld.ShopWeld = true;

            if (!weld.Insert())
            {
                throw new Exception("焊缝 Insert() 失败。");
            }

            return weld;
        }
    }
}

