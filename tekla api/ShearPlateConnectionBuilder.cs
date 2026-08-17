using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using TeklaPoint = Tekla.Structures.Geometry3d.Point;

namespace tekla_api
{
    public class ShearPlateConnectionBuilder
    {
        private const double EPS = 0.001;

        private readonly ShearPlateParams param;

        private Beam mainBeam;
        private Beam secBeam;

        private ContourPlate leftStiffenerPlate;
        private ContourPlate integratedPlate;
        private List<BoltArray> connectionBoltGroups = new List<BoltArray>();
        private Weld leftStiffenerWeld;
        private Weld integratedPlateWeld;
        private Fitting secBeamFitting;

        private string currentNodeId;
        private string currentNodeSourceKey;

        public ShearPlateConnectionBuilder(ShearPlateParams param)
        {
            this.param = param ?? throw new ArgumentNullException(nameof(param));
        }

        // =========================
        // Public API
        // =========================

        public void Create(Beam mainBeam, Beam secBeam)
        {
            this.mainBeam = mainBeam ?? throw new ArgumentNullException(nameof(mainBeam), "主梁对象为空。");
            this.secBeam = secBeam ?? throw new ArgumentNullException(nameof(secBeam), "次梁对象为空。");

            Model model = new Model();

            EnsureModelReady(model);
            WorkPlaneHandler workPlaneHandler = model.GetWorkPlaneHandler();
            TransformationPlane originalPlane = workPlaneHandler.GetCurrentTransformationPlane();

            try
            {
                // Beam.StartPoint / EndPoint are expressed in the current work plane.
                // PluginBase can run under a component-local plane, so all geometry must
                // be read and created under the global model plane.
                if (!workPlaneHandler.SetCurrentTransformationPlane(new TransformationPlane()))
                {
                    throw new Exception("无法切换到模型全局工作平面。");
                }

                if (!this.mainBeam.Select() || !this.secBeam.Select())
                {
                    throw new Exception("切换工作平面后无法重新读取主梁或次梁。");
                }

                ValidateParams(param);
                ValidateInputBeams();

                BeamData beamData = ReadBeamData();
                ConnectionFrame frame = BuildConnectionFrame(this.mainBeam, this.secBeam, param);
                ConnectionSemanticReferences references =
                    BuildSemanticReferences(beamData, frame);
                ValidateSemanticReferences(references);

                if (param.ShowDebugMessage)
                {
                    MessageBox.Show(frame.DebugMessage);
                }

                ConnectionGeometry geo = CalculateConnectionGeometry(beamData, param, frame, references);

                currentNodeId = Guid.NewGuid().ToString("N");
                currentNodeSourceKey = BuildNodeSourceKey(this.mainBeam, this.secBeam);

                ClearCurrentConnectionObjects();

                try
                {
                    if (geo.NeedSecBeamFitting)
                    {
                        secBeamFitting = CreateSecBeamFittingByParams(geo, frame);
                    }
                    else
                    {
                        secBeamFitting = null;
                    }

                    leftStiffenerPlate = CreateLeftStiffenerByParams(geo, param, frame);
                    integratedPlate = CreateIntegratedPlateByParams(geo, param, frame);
                    connectionBoltGroups = CreateBoltsByParams(geo, param, integratedPlate, frame);
                    leftStiffenerWeld = CreateWeldByParams(leftStiffenerPlate, param, "左侧加劲肋");
                    integratedPlateWeld = CreateWeldByParams(integratedPlate, param, "右侧一体板");

                    MarkCreatedObjects(currentNodeId, currentNodeSourceKey);

                    if (param.ReplaceExistingNodeForSameInputs)
                    {
                        DeletePreviousConnectionObjects(model, currentNodeSourceKey);
                    }

                    if (param.CommitModelChanges)
                    {
                        model.CommitChanges();
                    }

                    if (param.SelectCreatedObjects)
                    {
                        SelectCreatedObjects();
                    }

                    if (param.ShowDebugMessage)
                    {
                        MessageBox.Show(BuildSuccessMessage(geo, beamData, param));
                    }
                }
                catch
                {
                    // 如果中途失败，清理本次已经插入的半成品，避免模型残留垃圾对象。
                    ClearCurrentConnectionObjects();
                    if (param.CommitModelChanges)
                    {
                        model.CommitChanges();
                    }
                    throw;
                }
            }
            finally
            {
                workPlaneHandler.SetCurrentTransformationPlane(originalPlane);
            }
        }

        // =========================
        // Validation
        // =========================

        private void EnsureModelReady(Model model)
        {
            if (!model.GetConnectionStatus())
            {
                throw new Exception("未连接到 Tekla，请确认 Tekla Structures 已启动。");
            }

            ModelInfo info = model.GetInfo();

            if (info == null || string.IsNullOrWhiteSpace(info.ModelName))
            {
                throw new Exception("Tekla 已启动，但当前没有打开任何模型。");
            }
        }

        private void ValidateParams(ShearPlateParams p)
        {
            if (p.PlateThickness <= 0)
                throw new Exception("节点板厚度 PlateThickness 必须大于 0。");

            if (p.ErectionGap < 0)
                throw new Exception("安装间隙 ErectionGap 不能小于 0。");

            if (p.PlateSideSign != 1 && p.PlateSideSign != -1)
                throw new Exception("PlateSideSign 只能为 +1 或 -1。");

            if (p.ConnectionPlateHeightReduction < 0)
                throw new Exception("ConnectionPlateHeightReduction 不能小于 0。");

            if (p.MainStiffenerFlangeClearance < 0)
                throw new Exception("MainStiffenerFlangeClearance 不能小于 0。");

            if (p.TaperLength <= 0)
                throw new Exception("渐变长度 TaperLength 必须大于 0，当前节点不允许退化为台阶板。");

            if (p.BoltSize <= 0)
                throw new Exception("螺栓直径 BoltSize 必须大于 0。");

            if (string.IsNullOrWhiteSpace(p.BoltStandard))
                throw new Exception("螺栓标准 BoltStandard 不能为空。");

            if (p.BoltTolerance < 0)
                throw new Exception("螺栓孔公差 BoltTolerance 不能小于 0。");

            if (p.BoltColumnCount < 1)
                throw new Exception("螺栓列数 BoltColumnCount 必须至少为 1。");

            if (p.MinBoltRowCount < 1)
                throw new Exception("最小螺栓行数 MinBoltRowCount 必须至少为 1。");

            if (p.MaxBoltRowCount < p.MinBoltRowCount)
                throw new Exception("最大螺栓行数 MaxBoltRowCount 不能小于最小螺栓行数 MinBoltRowCount。");

            if (p.BoltEdgeX < 0 || p.BoltEdgeZ < 0)
                throw new Exception("螺栓边距 BoltEdgeX / BoltEdgeZ 不能小于 0。");

            if (p.BoltPitchX <= 0 || p.BoltPitchZ <= 0)
                throw new Exception("螺栓间距 BoltPitchX / BoltPitchZ 必须大于 0。");

            if (p.BoltFlangeClearance < 0)
                throw new Exception("BoltFlangeClearance 不能小于 0。");

            if (p.BoltCutLength <= 0)
                throw new Exception("BoltCutLength 必须大于 0。");

            if (p.WeldSize <= 0)
                throw new Exception("焊缝尺寸 WeldSize 必须大于 0。");

            if (p.ChamferSize <= 0)
                throw new Exception("倒角尺寸 ChamferSize 必须大于 0，左右加劲肋不允许取消倒角。");

            if (string.IsNullOrWhiteSpace(p.PlateMaterial))
                throw new Exception("节点板材质 PlateMaterial 不能为空。");
        }

        private void ValidateInputBeams()
        {
            if (mainBeam.Identifier.ID == secBeam.Identifier.ID)
                throw new Exception("主梁和次梁不能是同一个构件。");

            if (DistancePointToPoint(mainBeam.StartPoint, mainBeam.EndPoint) < EPS)
                throw new Exception("主梁长度为零，无法建立节点坐标系。");

            if (DistancePointToPoint(secBeam.StartPoint, secBeam.EndPoint) < EPS)
                throw new Exception("次梁长度为零，无法建立节点坐标系。");
        }

        // =========================
        // Data Reading
        // =========================

        private BeamData ReadBeamData()
        {
            BeamData data = new BeamData();

            data.MainWebX = mainBeam.StartPoint.X;
            data.SecWebY = secBeam.StartPoint.Y;

            RequirePositiveReportProperty(mainBeam, "主梁宽度", ref data.MainBeamWidth, "PROFILE.WIDTH", "WIDTH");
            RequirePositiveReportProperty(mainBeam, "主梁高度", ref data.MainBeamHeight, "PROFILE.HEIGHT", "HEIGHT");
            RequirePositiveReportProperty(mainBeam, "主梁腹板厚度", ref data.MainWebThickness,
                "PROFILE.WEB_THICKNESS", "WEB_THICKNESS", "WEB_THICKNESS_1", "WEB_THICKNESS_2");
            RequirePositiveReportProperty(mainBeam, "主梁翼缘厚度", ref data.MainFlangeThickness,
                "PROFILE.FLANGE_THICKNESS", "FLANGE_THICKNESS", "FLANGE_THICKNESS_1", "FLANGE_THICKNESS_2");

            RequirePositiveReportProperty(secBeam, "次梁高度", ref data.SecBeamHeight, "PROFILE.HEIGHT", "HEIGHT");
            RequirePositiveReportProperty(secBeam, "次梁腹板厚度", ref data.SecWebThickness,
                "PROFILE.WEB_THICKNESS", "WEB_THICKNESS", "WEB_THICKNESS_1", "WEB_THICKNESS_2");
            RequirePositiveReportProperty(secBeam, "次梁翼缘厚度", ref data.SecFlangeThickness,
                "PROFILE.FLANGE_THICKNESS", "FLANGE_THICKNESS", "FLANGE_THICKNESS_1", "FLANGE_THICKNESS_2");

            return data;
        }

        private void RequirePositiveReportProperty(Beam beam, string displayName, ref double value, params string[] propertyNames)
        {
            foreach (string propertyName in propertyNames)
            {
                double candidateValue = 0.0;

                if (beam.GetReportProperty(propertyName, ref candidateValue) && candidateValue > EPS)
                {
                    value = candidateValue;
                    return;
                }
            }

            throw new Exception(
                $"无法从构件 {beam.Profile.ProfileString} 读取有效的{displayName}。" +
                $"已尝试报告属性：{string.Join("、", propertyNames)}。"
            );
        }

        // =========================
        // Geometry Calculation
        // =========================

        private int GetAutoBoltRowCount(double availableHeight, ShearPlateParams p)
        {
            int rowCount = (int)Math.Floor(availableHeight / p.BoltPitchZ) + 1;

            if (rowCount < p.MinBoltRowCount)
                rowCount = p.MinBoltRowCount;

            if (rowCount > p.MaxBoltRowCount)
                rowCount = p.MaxBoltRowCount;

            // 二次保险：避免浮点误差或异常参数导致理论高度超过可用高度。
            while (rowCount > p.MinBoltRowCount)
            {
                double groupHeight = (rowCount - 1) * p.BoltPitchZ;

                if (groupHeight <= availableHeight + EPS)
                    break;

                rowCount--;
            }

            return rowCount;
        }
        private double DistancePointToPoint(TeklaPoint a, TeklaPoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;

            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        private double DistancePointToLine(TeklaPoint p, TeklaPoint a, TeklaPoint b)
        {
            Vector ap = new Vector(
                p.X - a.X,
                p.Y - a.Y,
                p.Z - a.Z
            );

            Vector ab = new Vector(
                b.X - a.X,
                b.Y - a.Y,
                b.Z - a.Z
            );

            double abLen = ab.GetLength();

            if (abLen < EPS)
                return DistancePointToPoint(p, a);

            Vector abUnit = ab.GetNormal();

            double projection = ap.Dot(abUnit);

            Vector closest = new Vector(
                a.X + abUnit.X * projection,
                a.Y + abUnit.Y * projection,
                a.Z + abUnit.Z * projection
            );

            double dx = p.X - closest.X;
            double dy = p.Y - closest.Y;
            double dz = p.Z - closest.Z;

            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private Vector ReverseVector(Vector v)
        {
            return new Vector(-v.X, -v.Y, -v.Z);
        }

        private TeklaPoint GetNearEndPoint(Beam mainBeam, Beam secBeam)
        {
            double dStart = DistancePointToLine(
                secBeam.StartPoint,
                mainBeam.StartPoint,
                mainBeam.EndPoint
            );

            double dEnd = DistancePointToLine(
                secBeam.EndPoint,
                mainBeam.StartPoint,
                mainBeam.EndPoint
            );

            return dStart <= dEnd ? secBeam.StartPoint : secBeam.EndPoint;
        }

        private TeklaPoint GetFarEndPoint(Beam mainBeam, Beam secBeam)
        {
            double dStart = DistancePointToLine(
                secBeam.StartPoint,
                mainBeam.StartPoint,
                mainBeam.EndPoint
            );

            double dEnd = DistancePointToLine(
                secBeam.EndPoint,
                mainBeam.StartPoint,
                mainBeam.EndPoint
            );

            return dStart <= dEnd ? secBeam.EndPoint : secBeam.StartPoint;
        }
        private TeklaPoint ProjectPointToLine(TeklaPoint p, TeklaPoint a, TeklaPoint b)
        {
            Vector ap = new Vector(
                p.X - a.X,
                p.Y - a.Y,
                p.Z - a.Z
            );

            Vector ab = new Vector(
                b.X - a.X,
                b.Y - a.Y,
                b.Z - a.Z
            );

            double abLen = ab.GetLength();

            if (abLen < EPS)
                return new TeklaPoint(a.X, a.Y, a.Z);

            Vector abUnit = ab.GetNormal();

            double projection = ap.Dot(abUnit);

            return new TeklaPoint(
                a.X + abUnit.X * projection,
                a.Y + abUnit.Y * projection,
                a.Z + abUnit.Z * projection
            );
        }

        private Vector GetSecBeamOutwardAxisX(Beam mainBeam, Beam secBeam)
        {
            TeklaPoint near = GetNearEndPoint(mainBeam, secBeam);
            TeklaPoint far = GetFarEndPoint(mainBeam, secBeam);

            Vector axisX = new Vector(
                far.X - near.X,
                far.Y - near.Y,
                far.Z - near.Z
            );

            return axisX.GetNormal();
        }
        private ConnectionFrame BuildConnectionFrame(Beam mainBeam, Beam secBeam, ShearPlateParams p)
        {
            CoordinateSystem secCS = secBeam.GetCoordinateSystem();

            Vector axisX = GetSecBeamOutwardAxisX(mainBeam, secBeam);

            Vector secAxisX = secCS.AxisX.GetNormal();
            Vector secAxisY = secCS.AxisY.GetNormal();
            Vector secAxisZ = secAxisX.Cross(secAxisY).GetNormal();

            Vector globalUp = new Vector(0, 0, 1);

            Vector axisZ;

            // 从次梁局部 Y / Z 两个截面方向中，找更接近全局竖向的一个作为节点局部 Z
            if (Math.Abs(secAxisY.Dot(globalUp)) >= Math.Abs(secAxisZ.Dot(globalUp)))
            {
                axisZ = secAxisY;
            }
            else
            {
                axisZ = secAxisZ;
            }

            // 保证 Z 方向向上
            if (axisZ.Dot(globalUp) < 0)
            {
                axisZ = ReverseVector(axisZ);
            }

            // 由 Z 和 X 反推 Y，保证右手系：X × Y = Z
            Vector axisY = axisZ.Cross(axisX).GetNormal();

            // 重新计算 Z，消除数值误差，但不允许被 PlateSideSign 翻转
            axisZ = axisX.Cross(axisY).GetNormal();

            // 再次保证 Z 向上
            if (axisZ.Dot(globalUp) < 0)
            {
                axisY = ReverseVector(axisY);
                axisZ = axisX.Cross(axisY).GetNormal();
            }

            // =========================
            // V3.8 Origin 精确化
            // Origin 不再直接取次梁近端，而是取主梁轴线与次梁轴线的理论交点/最近点。
            // =========================

            TeklaPoint secNearPoint = GetNearEndPoint(mainBeam, secBeam);
            TeklaPoint secFarPoint = GetFarEndPoint(mainBeam, secBeam);

            Vector mainAxis = new Vector(
                mainBeam.EndPoint.X - mainBeam.StartPoint.X,
                mainBeam.EndPoint.Y - mainBeam.StartPoint.Y,
                mainBeam.EndPoint.Z - mainBeam.StartPoint.Z
            ).GetNormal();

            Vector secAxis = new Vector(
                secFarPoint.X - secNearPoint.X,
                secFarPoint.Y - secNearPoint.Y,
                secFarPoint.Z - secNearPoint.Z
            ).GetNormal();

            TeklaPoint mainClosest;
            TeklaPoint secClosest;

            TeklaPoint origin;

            if (TryGetClosestPointsBetweenLines(
                mainBeam.StartPoint,
                mainAxis,
                secNearPoint,
                secAxis,
                out mainClosest,
                out secClosest))
            {
                // 正交或斜交时，取两条轴线最近点的中点作为节点理论原点
                origin = MidPoint(mainClosest, secClosest);
            }
            else
            {
                // 平行或异常情况兜底：仍然使用次梁近端
                mainClosest = ProjectPointToLine(secNearPoint, mainBeam.StartPoint, mainBeam.EndPoint);
                secClosest = secNearPoint;
                origin = secNearPoint;
            }


            CoordinateSystem cs = new CoordinateSystem(origin, axisX, axisY);
            TransformationPlane plane = new TransformationPlane(cs);

            ConnectionFrame frame = new ConnectionFrame();

            frame.Origin = origin;
            frame.AxisX = axisX;
            frame.AxisY = axisY;
            frame.AxisZ = axisZ;
            frame.CoordinateSystem = cs;
            frame.Plane = plane;

            frame.SecNearPoint = secNearPoint;
            frame.SecFarPoint = secFarPoint;
            frame.MainAxisPointAtNode = mainClosest;
            frame.SecAxisPointAtNode = secClosest;

            // 注意：这里 plane 已经建立，可以转局部坐标
            TeklaPoint secNearLocal = plane.TransformationMatrixToLocal.Transform(secNearPoint);
            TeklaPoint mainAxisLocal = plane.TransformationMatrixToLocal.Transform(mainClosest);

            frame.SecNearPointLocalX = secNearLocal.X;
            frame.MainAxisPointLocalX = mainAxisLocal.X;


            StringBuilder sb = new StringBuilder();

            sb.AppendLine("========== ConnectionFrame Debug ==========");
            sb.AppendLine();

            sb.AppendLine("节点局部坐标定义：");
            sb.AppendLine("AxisX：次梁轴线方向，从主梁指向次梁外端");
            sb.AppendLine("AxisY：节点局部板厚基准方向 / 腹板法向");
            sb.AppendLine("PlateSideSign：控制板中心局部Y取正侧或负侧");
            sb.AppendLine("AxisZ：梁高方向，尽量向全局上方");
            sb.AppendLine();

            sb.AppendLine($"Origin = ({origin.X:F1}, {origin.Y:F1}, {origin.Z:F1})");
            sb.AppendLine();

            sb.AppendLine($"AxisX = ({axisX.X:F3}, {axisX.Y:F3}, {axisX.Z:F3})");
            sb.AppendLine($"AxisY = ({axisY.X:F3}, {axisY.Y:F3}, {axisY.Z:F3})");
            sb.AppendLine($"AxisZ = ({axisZ.X:F3}, {axisZ.Y:F3}, {axisZ.Z:F3})");
            sb.AppendLine();

            sb.AppendLine("次梁 GetCoordinateSystem 原始轴：");
            sb.AppendLine($"SecCS.Origin = ({secCS.Origin.X:F1}, {secCS.Origin.Y:F1}, {secCS.Origin.Z:F1})");
            sb.AppendLine($"SecCS.AxisX = ({secAxisX.X:F3}, {secAxisX.Y:F3}, {secAxisX.Z:F3})");
            sb.AppendLine($"SecCS.AxisY = ({secAxisY.X:F3}, {secAxisY.Y:F3}, {secAxisY.Z:F3})");
            sb.AppendLine($"SecCS.AxisZ = X×Y = ({secAxisZ.X:F3}, {secAxisZ.Y:F3}, {secAxisZ.Z:F3})");
            sb.AppendLine();

            sb.AppendLine("校验：");
            sb.AppendLine($"AxisX · AxisY = {axisX.Dot(axisY):F6}");
            sb.AppendLine($"AxisX · AxisZ = {axisX.Dot(axisZ):F6}");
            sb.AppendLine($"AxisY · AxisZ = {axisY.Dot(axisZ):F6}");
            sb.AppendLine();
            sb.AppendLine("V3.8 Origin 精确化：");
            sb.AppendLine($"SecNearPoint = ({secNearPoint.X:F1}, {secNearPoint.Y:F1}, {secNearPoint.Z:F1})");
            sb.AppendLine($"SecFarPoint  = ({secFarPoint.X:F1}, {secFarPoint.Y:F1}, {secFarPoint.Z:F1})");
            sb.AppendLine($"MainAxisPointAtNode = ({mainClosest.X:F1}, {mainClosest.Y:F1}, {mainClosest.Z:F1})");
            sb.AppendLine($"SecAxisPointAtNode  = ({secClosest.X:F1}, {secClosest.Y:F1}, {secClosest.Z:F1})");
            sb.AppendLine($"SecNearPointLocalX = {frame.SecNearPointLocalX:F1}");
            sb.AppendLine($"MainAxisPointLocalX = {frame.MainAxisPointLocalX:F1}");
            sb.AppendLine();


            sb.AppendLine($"PlateSideSign = {p.PlateSideSign}");

            frame.DebugMessage = sb.ToString();

            return frame;
        }
        private TeklaPoint ToGlobal(ConnectionFrame frame, double x, double y, double z)
        {
            TeklaPoint localPoint = new TeklaPoint(x, y, z);

            return frame.Plane.TransformationMatrixToGlobal.Transform(localPoint);
        }

        private TeklaPoint ToLocal(ConnectionFrame frame, TeklaPoint globalPoint)
        {
            return frame.Plane.TransformationMatrixToLocal.Transform(globalPoint);
        }

        private double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
        private int GetEffectiveMinBoltRowCount(ShearPlateParams p)
        {
            if (p.AutoAdjustGeometry && p.AllowSingleBoltRow)
            {
                return 1;
            }

            return p.MinBoltRowCount;
        }
        private bool TrySolveBoltRows(
     double availableHeight,
     ShearPlateParams p,
     out int rowCount,
     out double pitchZ,
     out string message)
        {
            rowCount = 0;
            pitchZ = p.BoltPitchZ;
            message = "";

            int effectiveMinRows = GetEffectiveMinBoltRowCount(p);
            int preferredRows = p.PreferredBoltRowCount;

            if (preferredRows < effectiveMinRows)
                preferredRows = effectiveMinRows;

            if (preferredRows > p.MaxBoltRowCount)
                preferredRows = p.MaxBoltRowCount;

            // =========================
            // 1. 优先尝试推荐行数
            // =========================
            if (TryFitSpecificRowCount(
                availableHeight,
                preferredRows,
                p.BoltPitchZ,
                p.MinBoltPitchZ,
                p.AllowCompressBoltPitchZ && p.AutoAdjustGeometry,
                out double preferredPitch,
                out string preferredMsg))
            {
                rowCount = preferredRows;
                pitchZ = preferredPitch;
                message = $"采用推荐行数 {preferredRows} 行。{preferredMsg}";
                return true;
            }

            // =========================
            // 2. 空间不足时，允许减少行数
            // =========================
            if (p.AllowAutoDecreaseBoltRows)
            {
                for (int rows = preferredRows - 1; rows >= effectiveMinRows; rows--)
                {
                    if (TryFitSpecificRowCount(
                        availableHeight,
                        rows,
                        p.BoltPitchZ,
                        p.MinBoltPitchZ,
                        p.AllowCompressBoltPitchZ && p.AutoAdjustGeometry,
                        out double solvedPitch,
                        out string solvedMsg))
                    {
                        rowCount = rows;
                        pitchZ = solvedPitch;
                        message = $"推荐行数放不下，自动减少为 {rows} 行。{solvedMsg}";
                        return true;
                    }
                }
            }
            // =========================
            // 3. 只有明确允许时，才自动增加行数
            // =========================
            if (p.AllowAutoIncreaseBoltRows)
            {
                for (int rows = preferredRows + 1; rows <= p.MaxBoltRowCount; rows++)
                {
                    if (TryFitSpecificRowCount(
                        availableHeight,
                        rows,
                        p.BoltPitchZ,
                        p.MinBoltPitchZ,
                        p.AllowCompressBoltPitchZ && p.AutoAdjustGeometry,
                        out double solvedPitch,
                        out string solvedMsg))
                    {
                        rowCount = rows;
                        pitchZ = solvedPitch;
                        message = $"允许自动增加行数，采用 {rows} 行。{solvedMsg}";
                        return true;
                    }
                }
            }
            message =
                "无法在Z向可用高度内布置螺栓。\n" +
                $"AvailableHeight={availableHeight:F1}, PreferredRows={preferredRows}, MinRows={effectiveMinRows}, MaxRows={p.MaxBoltRowCount}, MinPitchZ={p.MinBoltPitchZ:F1}";

            return false;
        }
        private bool TryFitSpecificRowCount(
    double availableHeight,
    int rows,
    double preferredPitchZ,
    double minPitchZ,
    bool allowCompressPitch,
    out double solvedPitchZ,
    out string message)
        {
            solvedPitchZ = preferredPitchZ;
            message = "";

            if (rows <= 1)
            {
                solvedPitchZ = 0.0;
                message = "采用单行螺栓。";
                return true;
            }

            double requiredHeight = (rows - 1) * preferredPitchZ;

            if (requiredHeight <= availableHeight + EPS)
            {
                solvedPitchZ = preferredPitchZ;
                message = "采用推荐行距。";
                return true;
            }

            if (allowCompressPitch)
            {
                double compressedPitch = availableHeight / (rows - 1);

                if (compressedPitch >= minPitchZ - EPS)
                {
                    solvedPitchZ = compressedPitch;
                    message = $"行距由 {preferredPitchZ:F1} 自动压缩为 {solvedPitchZ:F1}。";
                    return true;
                }
            }

            message =
                $"指定 {rows} 行无法布置。" +
                $"RequiredHeight={requiredHeight:F1}, AvailableHeight={availableHeight:F1}";

            return false;
        }
        private int GetPreferredBoltRowCount(ShearPlateParams p)
        {
            int effectiveMinRows = GetEffectiveMinBoltRowCount(p);

            int preferredRows = p.PreferredBoltRowCount;

            if (preferredRows < effectiveMinRows)
                preferredRows = effectiveMinRows;

            if (preferredRows > p.MaxBoltRowCount)
                preferredRows = p.MaxBoltRowCount;

            return preferredRows;
        }
        private double GetRequiredConnectionLengthByBoltColumns(
     int columns,
     double pitchX,
     double edgeX,
     double cutOffsetInSegment,
     ShearPlateParams p)
        {
            double boltGroupWidth = 0.0;

            if (columns > 1)
            {
                boltGroupWidth = (columns - 1) * pitchX;
            }

            // 连接段从 X1 开始，但螺栓必须布置在切割面之后
            // requiredLength = X1到切割面的距离 + 切割面后边距 + 螺栓组宽度 + 末端边距
            return cutOffsetInSegment
                + 2.0 * edgeX
                + boltGroupWidth
                + p.CompactPlateExtraLength;
        }

        private double GetRequiredPlateHeightByBoltRows(int rows, double pitchZ, double edgeZ, ShearPlateParams p)
        {
            double boltGroupHeight = 0.0;

            if (rows > 1)
            {
                boltGroupHeight = (rows - 1) * pitchZ;
            }

            return 2.0 * edgeZ + boltGroupHeight + p.CompactPlateExtraHeight;
        }
        private double GetMaxConnectionPlateHeightByBeam(BeamData d, ShearPlateParams p)
        {
            double maxBySecBeam = d.SecBeamHeight * p.MaxConnPlateHeightRatioToSecBeam;
            double maxByMainWeb = d.MainBeamHeight - 2.0 * d.MainFlangeThickness;

            double maxHeight = Math.Min(maxBySecBeam, maxByMainWeb);

            if (maxHeight < p.MinConnPlateHeight)
            {
                maxHeight = p.MinConnPlateHeight;
            }

            return maxHeight;
        }
        private BoltZLayoutSolution SolveBoltZLayout(BeamData d, ShearPlateParams p)
        {
            BoltZLayoutSolution s = new BoltZLayoutSolution();
            StringBuilder msg = new StringBuilder();

            int effectiveMinRows = GetEffectiveMinBoltRowCount(p);
            int preferredRows = GetPreferredBoltRowCount(p);

            double maxPlateHeight = GetMaxConnectionPlateHeightByBeam(d, p);
            double maxBoltGroupHeightByWeb = GetMaxBoltGroupHeightBySecBeamWeb(d, p);

            s.MaxPlateHeight = maxPlateHeight;

            // =========================
            // 1. 构造候选行数
            // =========================
            List<int> candidateRows = new List<int>();

            candidateRows.Add(preferredRows);

            if (p.AllowAutoIncreaseBoltRows && !p.ForceBoltRowCount)
            {
                for (int r = preferredRows + 1; r <= p.MaxBoltRowCount; r++)
                {
                    if (!candidateRows.Contains(r))
                        candidateRows.Add(r);
                }
            }

            if (p.AllowAutoDecreaseBoltRows && !p.ForceBoltRowCount)
            {
                for (int r = preferredRows - 1; r >= effectiveMinRows; r--)
                {
                    if (!candidateRows.Contains(r))
                        candidateRows.Add(r);
                }
            }

            if (p.ForceBoltRowCount)
            {
                candidateRows.Clear();
                candidateRows.Add(preferredRows);
            }

            // =========================
            // 2. 求解变量
            // =========================
            bool solved = false;

            int bestRows = 0;
            double bestPitchZ = p.BoltPitchZ;
            double bestEdgeZ = p.BoltEdgeZ;
            double bestRequiredHeight = 0.0;

            // =========================
            // 3. 遍历候选行数
            // =========================
            foreach (int rows in candidateRows)
            {
                // -------------------------
                // A. 推荐边距 + 推荐行距
                // -------------------------
                double edgeZ = p.BoltEdgeZ;
                double pitchZ = rows > 1 ? p.BoltPitchZ : 0.0;

                double currentBoltGroupHeight = Math.Max(0.0, (rows - 1) * pitchZ);
                double currentRequiredHeight = GetRequiredPlateHeightByBoltRows(rows, pitchZ, edgeZ, p);

                if (currentRequiredHeight <= maxPlateHeight + EPS &&
                    currentBoltGroupHeight <= maxBoltGroupHeightByWeb + EPS)
                {
                    bestRows = rows;
                    bestPitchZ = pitchZ;
                    bestEdgeZ = edgeZ;
                    bestRequiredHeight = currentRequiredHeight;
                    solved = true;

                    if (rows == preferredRows)
                        msg.AppendLine($"采用推荐行数 {rows} 行，推荐边距和推荐行距。");
                    else
                        msg.AppendLine($"推荐行数放不下，自动调整为 {rows} 行，采用推荐边距和推荐行距。");

                    break;
                }

                // -------------------------
                // B. 最小边距 + 推荐行距
                // -------------------------
                if (p.AutoAdjustGeometry && p.AllowReduceBoltEdgeZ && p.MinBoltEdgeZ < p.BoltEdgeZ - EPS)
                {
                    edgeZ = p.MinBoltEdgeZ;
                    pitchZ = rows > 1 ? p.BoltPitchZ : 0.0;

                    currentBoltGroupHeight = Math.Max(0.0, (rows - 1) * pitchZ);
                    currentRequiredHeight = GetRequiredPlateHeightByBoltRows(rows, pitchZ, edgeZ, p);

                    if (currentRequiredHeight <= maxPlateHeight + EPS &&
                        currentBoltGroupHeight <= maxBoltGroupHeightByWeb + EPS)
                    {
                        bestRows = rows;
                        bestPitchZ = pitchZ;
                        bestEdgeZ = edgeZ;
                        bestRequiredHeight = currentRequiredHeight;
                        solved = true;

                        msg.AppendLine($"Z向空间不足，BoltEdgeZ 由 {p.BoltEdgeZ:F1} 自动减小为 {edgeZ:F1}。");

                        if (rows == preferredRows)
                            msg.AppendLine($"采用推荐行数 {rows} 行，采用推荐行距。");
                        else
                            msg.AppendLine($"推荐行数放不下，自动调整为 {rows} 行，采用推荐行距。");

                        break;
                    }
                }

                // -------------------------
                // C. 最小边距/推荐边距 + 压缩行距
                // -------------------------
                if (p.AutoAdjustGeometry && p.AllowCompressBoltPitchZ && rows > 1)
                {
                    edgeZ = p.AllowReduceBoltEdgeZ ? p.MinBoltEdgeZ : p.BoltEdgeZ;

                    double availableForPitchByPlate =
                        maxPlateHeight
                        - 2.0 * edgeZ
                        - p.CompactPlateExtraHeight;

                    double availableForPitch = Math.Min(
                        availableForPitchByPlate,
                        maxBoltGroupHeightByWeb
                    );

                    if (availableForPitch >= 0.0)
                    {
                        double compressedPitch = availableForPitch / (rows - 1);

                        if (compressedPitch >= p.MinBoltPitchZ - EPS)
                        {
                            pitchZ = Math.Min(p.BoltPitchZ, compressedPitch);

                            currentBoltGroupHeight = Math.Max(0.0, (rows - 1) * pitchZ);
                            currentRequiredHeight = GetRequiredPlateHeightByBoltRows(rows, pitchZ, edgeZ, p);

                            if (currentRequiredHeight <= maxPlateHeight + EPS &&
                                currentBoltGroupHeight <= maxBoltGroupHeightByWeb + EPS)
                            {
                                bestRows = rows;
                                bestPitchZ = pitchZ;
                                bestEdgeZ = edgeZ;
                                bestRequiredHeight = currentRequiredHeight;
                                solved = true;

                                if (Math.Abs(edgeZ - p.BoltEdgeZ) > EPS)
                                {
                                    msg.AppendLine($"Z向空间不足，BoltEdgeZ 由 {p.BoltEdgeZ:F1} 自动减小为 {edgeZ:F1}。");
                                }

                                msg.AppendLine($"行距由 {p.BoltPitchZ:F1} 自动压缩为 {pitchZ:F1}。");

                                if (rows == preferredRows)
                                    msg.AppendLine($"采用推荐行数 {rows} 行。");
                                else
                                    msg.AppendLine($"推荐行数放不下，自动调整为 {rows} 行。");

                                break;
                            }
                        }
                    }
                }
            }

            // =========================
            // 4. 未求解成功
            // =========================
            if (!solved)
            {
                s.Success = false;
                s.Message =
                    "无法在梁高限制内布置螺栓并生成连接板。\n" +
                    $"PreferredRows={preferredRows}, MinRows={effectiveMinRows}, MaxRows={p.MaxBoltRowCount}\n" +
                    $"MaxPlateHeight={maxPlateHeight:F1}, MaxBoltGroupHeightByWeb={maxBoltGroupHeightByWeb:F1}\n" +
                    $"BoltEdgeZ={p.BoltEdgeZ:F1}, MinBoltEdgeZ={p.MinBoltEdgeZ:F1}, MinPitchZ={p.MinBoltPitchZ:F1}";

                return s;
            }

            // =========================
            // 5. 最终连接板高度
            // =========================
            double finalPlateHeight;

            if (p.BindPlateHeightToBoltLayout && p.CompactPlateHeightByBoltLayout)
            {
                finalPlateHeight = Math.Max(p.MinConnPlateHeight, bestRequiredHeight);
            }
            else
            {
                double preferredConnHeight = d.SecBeamHeight - p.ConnectionPlateHeightReduction;
                finalPlateHeight = Clamp(preferredConnHeight, p.MinConnPlateHeight, maxPlateHeight);
            }

            if (finalPlateHeight > maxPlateHeight)
            {
                finalPlateHeight = maxPlateHeight;
            }

            if (finalPlateHeight < bestRequiredHeight - EPS)
            {
                s.Success = false;
                s.Message =
                    "最终连接板高度小于螺栓布置所需高度。\n" +
                    $"FinalPlateHeight={finalPlateHeight:F1}, RequiredHeight={bestRequiredHeight:F1}";

                return s;
            }

            // =========================
            // 6. 连接板 Z 范围
            // 当前局部坐标：次梁顶约 Z=0，底约 Z=-H
            // 连接板按次梁高度居中
            // =========================
            double zConnTop = -(d.SecBeamHeight / 2.0 - finalPlateHeight / 2.0);
            double zConnBottom = zConnTop - finalPlateHeight;

            double zStiffTop = -d.MainFlangeThickness;
            double zStiffBottom = zStiffTop - (d.MainBeamHeight - 2.0 * d.MainFlangeThickness);

            if (zConnTop > zStiffTop)
            {
                zConnTop = zStiffTop;
                zConnBottom = zConnTop - finalPlateHeight;
                msg.AppendLine("连接板顶部超出主梁腹板净高，已向下调整。");
            }

            if (zConnBottom < zStiffBottom)
            {
                zConnBottom = zStiffBottom;
                zConnTop = zConnBottom + finalPlateHeight;
                msg.AppendLine("连接板底部超出主梁腹板净高，已向上调整。");
            }

            // =========================
            // 7. 螺栓可用范围
            // =========================
            double plateTopLimitZ = zConnTop - bestEdgeZ;
            double plateBottomLimitZ = zConnBottom + bestEdgeZ;

            double secWebTopLimitZ = -d.SecFlangeThickness - p.BoltFlangeClearance;
            double secWebBottomLimitZ = -d.SecBeamHeight + d.SecFlangeThickness + p.BoltFlangeClearance;

            double boltTopLimitZ = Math.Min(plateTopLimitZ, secWebTopLimitZ);
            double boltBottomLimitZ = Math.Max(plateBottomLimitZ, secWebBottomLimitZ);
            double boltAvailableHeight = boltTopLimitZ - boltBottomLimitZ;

            double finalBoltGroupHeight = Math.Max(0.0, (bestRows - 1) * bestPitchZ);

            if (boltAvailableHeight < finalBoltGroupHeight - EPS)
            {
                s.Success = false;
                s.Message =
                    "连接板高度虽然满足螺栓理论高度，但受翼缘避让限制后螺栓可用空间不足。\n" +
                    $"BoltAvailableHeight={boltAvailableHeight:F1}, BoltGroupHeight={finalBoltGroupHeight:F1}";

                return s;
            }

            double boltAreaMidZ = (boltTopLimitZ + boltBottomLimitZ) / 2.0;

            double boltTopZ;
            double boltBottomZ;

            if (p.CenterBoltGroupInAvailableHeight)
            {
                boltTopZ = boltAreaMidZ + finalBoltGroupHeight / 2.0;
                boltBottomZ = boltAreaMidZ - finalBoltGroupHeight / 2.0;
            }
            else
            {
                boltTopZ = boltTopLimitZ;
                boltBottomZ = boltTopZ - finalBoltGroupHeight;
            }

            // =========================
            // 8. 输出结果
            // =========================
            s.Success = true;

            s.RowCount = bestRows;
            s.PitchZ = bestPitchZ;
            s.EdgeZ = bestEdgeZ;

            s.BoltGroupHeight = finalBoltGroupHeight;
            s.RequiredPlateHeight = bestRequiredHeight;
            s.FinalPlateHeight = finalPlateHeight;

            s.ZConnTop = zConnTop;
            s.ZConnBottom = zConnBottom;

            s.BoltTopLimitZ = boltTopLimitZ;
            s.BoltBottomLimitZ = boltBottomLimitZ;
            s.BoltAvailableHeight = boltAvailableHeight;

            s.BoltTopZ = boltTopZ;
            s.BoltBottomZ = boltBottomZ;
            s.BoltAreaMidZ = boltAreaMidZ;

            s.BoltTopEdgeZ = zConnTop - boltTopZ;
            s.BoltBottomEdgeZ = boltBottomZ - zConnBottom;

            s.Message = msg.ToString();

            return s;
        }
        private BoltXLayoutSolution SolveBoltXLayout(ShearPlateParams p, double x1, double cutPlaneX)
        {
            double cutOffsetInSegment = cutPlaneX - x1;

            if (cutOffsetInSegment < 0.0)
                cutOffsetInSegment = 0.0;

            BoltXLayoutSolution s = new BoltXLayoutSolution();
            StringBuilder msg = new StringBuilder();

            int preferredColumns = Math.Max(1, p.BoltColumnCount);

            // =========================
            // 1. 构造候选列数
            // =========================
            List<int> candidateColumns = new List<int>();
            candidateColumns.Add(preferredColumns);

            if (!p.ForceBoltColumnCount)
            {
                if (p.AllowAutoDecreaseBoltColumns)
                {
                    for (int c = preferredColumns - 1; c >= 1; c--)
                    {
                        if (!candidateColumns.Contains(c))
                            candidateColumns.Add(c);
                    }
                }

                // 当前没有 MaxBoltColumnCount，暂不自动增加列数
                // 后续如果需要，可增加 MaxBoltColumnCount 后扩展这里
            }

            // =========================
            // 2. 最大连接段长度
            // =========================
            double maxConnectionLength = p.AutoAdjustGeometry
                ? p.MaxAutoConnectionSegmentLength
                : double.MaxValue;

            // =========================
            // 3. 求解变量
            // =========================
            bool solved = false;

            int bestColumns = 0;
            double bestPitchX = p.BoltPitchX;
            double bestEdgeX = p.BoltEdgeX;
            double bestRequiredLength = 0.0;

            // =========================
            // 4. 遍历候选列数
            // =========================
            foreach (int columns in candidateColumns)
            {
                // -------------------------
                // A. 推荐边距 + 推荐列距
                // -------------------------
                double edgeX = p.BoltEdgeX;
                double pitchX = columns > 1 ? p.BoltPitchX : 0.0;

                double requiredLength = GetRequiredConnectionLengthByBoltColumns(columns, pitchX, edgeX, cutOffsetInSegment, p);

                if (requiredLength <= maxConnectionLength + EPS)
                {
                    bestColumns = columns;
                    bestPitchX = pitchX;
                    bestEdgeX = edgeX;
                    bestRequiredLength = requiredLength;
                    solved = true;

                    if (columns == preferredColumns)
                        msg.AppendLine($"采用推荐列数 {columns} 列，推荐边距和推荐列距。");
                    else
                        msg.AppendLine($"推荐列数放不下，自动调整为 {columns} 列，采用推荐边距和推荐列距。");

                    break;
                }

                // -------------------------
                // B. 最小边距 + 推荐列距
                // -------------------------
                if (p.AutoAdjustGeometry && p.AllowReduceBoltEdgeX && p.MinBoltEdgeX < p.BoltEdgeX - EPS)
                {
                    edgeX = p.MinBoltEdgeX;
                    pitchX = columns > 1 ? p.BoltPitchX : 0.0;

                    requiredLength = GetRequiredConnectionLengthByBoltColumns(columns, pitchX, edgeX, cutOffsetInSegment, p);

                    if (requiredLength <= maxConnectionLength + EPS)
                    {
                        bestColumns = columns;
                        bestPitchX = pitchX;
                        bestEdgeX = edgeX;
                        bestRequiredLength = requiredLength;
                        solved = true;

                        msg.AppendLine($"X向空间不足，BoltEdgeX 由 {p.BoltEdgeX:F1} 自动减小为 {edgeX:F1}。");

                        if (columns == preferredColumns)
                            msg.AppendLine($"采用推荐列数 {columns} 列，采用推荐列距。");
                        else
                            msg.AppendLine($"推荐列数放不下，自动调整为 {columns} 列，采用推荐列距。");

                        break;
                    }
                }

                // -------------------------
                // C. 最小边距/推荐边距 + 压缩列距
                // -------------------------
                if (p.AutoAdjustGeometry && p.AllowCompressBoltPitchX && columns > 1)
                {
                    edgeX = p.AllowReduceBoltEdgeX ? p.MinBoltEdgeX : p.BoltEdgeX;

                    double availableForPitch =
    maxConnectionLength
    - cutOffsetInSegment
    - 2.0 * edgeX
    - p.CompactPlateExtraLength;

                    if (availableForPitch >= 0.0)
                    {
                        double compressedPitch = availableForPitch / (columns - 1);

                        if (compressedPitch >= p.MinBoltPitchX - EPS)
                        {
                            pitchX = Math.Min(p.BoltPitchX, compressedPitch);

                            requiredLength = GetRequiredConnectionLengthByBoltColumns(columns, pitchX, edgeX, cutOffsetInSegment, p);

                            if (requiredLength <= maxConnectionLength + EPS)
                            {
                                bestColumns = columns;
                                bestPitchX = pitchX;
                                bestEdgeX = edgeX;
                                bestRequiredLength = requiredLength;
                                solved = true;

                                if (Math.Abs(edgeX - p.BoltEdgeX) > EPS)
                                {
                                    msg.AppendLine($"X向空间不足，BoltEdgeX 由 {p.BoltEdgeX:F1} 自动减小为 {edgeX:F1}。");
                                }

                                msg.AppendLine($"列距由 {p.BoltPitchX:F1} 自动压缩为 {pitchX:F1}。");

                                if (columns == preferredColumns)
                                    msg.AppendLine($"采用推荐列数 {columns} 列。");
                                else
                                    msg.AppendLine($"推荐列数放不下，自动调整为 {columns} 列。");

                                break;
                            }
                        }
                    }
                }
            }

            // =========================
            // 5. 失败
            // =========================
            if (!solved)
            {
                s.Success = false;
                s.Message =
                    "无法在连接段长度限制内布置螺栓列。\n" +
                    $"Columns={preferredColumns}, MaxConnectionLength={maxConnectionLength:F1}\n" +
                    $"BoltEdgeX={p.BoltEdgeX:F1}, MinBoltEdgeX={p.MinBoltEdgeX:F1}, " +
                    $"BoltPitchX={p.BoltPitchX:F1}, MinBoltPitchX={p.MinBoltPitchX:F1}";

                return s;
            }

            // =========================
            // 6. 最终连接段长度
            // =========================
            double finalConnectionLength;

            if (p.BindPlateLengthToBoltLayout && p.CompactPlateLengthByBoltLayout)
            {
                finalConnectionLength = Math.Max(p.MinConnectionSegmentLength, bestRequiredLength);
            }
            else
            {
                finalConnectionLength = Math.Max(p.MinConnectionSegmentLength, bestRequiredLength);
            }

            if (p.AutoAdjustGeometry && finalConnectionLength > p.MaxAutoConnectionSegmentLength)
            {
                finalConnectionLength = p.MaxAutoConnectionSegmentLength;
            }

            if (finalConnectionLength < bestRequiredLength - EPS)
            {
                s.Success = false;
                s.Message =
                    "最终连接段长度小于螺栓布置所需长度。\n" +
                    $"FinalConnectionLength={finalConnectionLength:F1}, RequiredLength={bestRequiredLength:F1}";

                return s;
            }

            // =========================
            // 7. 计算螺栓在连接段内部的位置
            // =========================
            double boltGroupWidth = Math.Max(0.0, (bestColumns - 1) * bestPitchX);

            double actualEdgeX = bestEdgeX;

            // 螺栓组必须布置在切割面之后
            double firstBoltXInSegment = cutOffsetInSegment + actualEdgeX;
            double lastBoltXInSegment = firstBoltXInSegment + boltGroupWidth;

            // 如果允许居中，注意只能在“切割面之后的有效连接段”内居中
            if (p.CenterBoltGroupInConnectionSegment)
            {
                double usableLengthAfterCut = finalConnectionLength - cutOffsetInSegment;

                if (usableLengthAfterCut > boltGroupWidth + 2.0 * bestEdgeX)
                {
                    double freeAfterCut = usableLengthAfterCut - boltGroupWidth;
                    actualEdgeX = freeAfterCut / 2.0;

                    firstBoltXInSegment = cutOffsetInSegment + actualEdgeX;
                    lastBoltXInSegment = firstBoltXInSegment + boltGroupWidth;
                }
            }
            // =========================
            // 8. 输出
            // =========================
            s.Success = true;

            s.ColumnCount = bestColumns;
            s.PitchX = bestPitchX;
            s.EdgeX = actualEdgeX;

            s.BoltGroupWidth = boltGroupWidth;
            s.RequiredConnectionLength = bestRequiredLength;
            s.FinalConnectionLength = finalConnectionLength;

            s.FirstBoltXInSegment = firstBoltXInSegment;
            s.LastBoltXInSegment = lastBoltXInSegment;

            s.BoltLeftEdgeX = firstBoltXInSegment;
            s.BoltRightEdgeX = finalConnectionLength - lastBoltXInSegment;

            s.Message = msg.ToString();

            return s;
        }

        private double GetMaxBoltGroupHeightBySecBeamWeb(BeamData d, ShearPlateParams p)
        {
            double maxBoltGroupHeight =
                d.SecBeamHeight
                - 2.0 * d.SecFlangeThickness
                - 2.0 * p.BoltFlangeClearance;

            if (maxBoltGroupHeight < 0.0)
                maxBoltGroupHeight = 0.0;

            return maxBoltGroupHeight;
        }

        private ConnectionSemanticReferences BuildSemanticReferences(
            BeamData data,
            ConnectionFrame frame)
        {
            return new ConnectionSemanticReferences
            {
                // The frame origin is the theoretical intersection/closest point of
                // the main and secondary member axes. These references intentionally
                // preserve the numerical behavior of the established V3.8 algorithm.
                MainBeamWebCenterPlaneX = frame.MainAxisPointLocalX,
                MainBeamOuterFaceTowardSecondaryX =
                    frame.MainAxisPointLocalX + data.MainBeamWidth / 2.0,
                MainBeamTopFlangeInnerFaceZ = -data.MainFlangeThickness,
                MainBeamBottomFlangeInnerFaceZ =
                    -data.MainBeamHeight + data.MainFlangeThickness,
                SecondaryBeamWebCenterPlaneY = 0.0,
                SecondaryBeamNearEndFaceX = frame.SecNearPointLocalX
            };
        }

        private void ValidateSemanticReferences(ConnectionSemanticReferences references)
        {
            if (double.IsNaN(references.MainBeamOuterFaceTowardSecondaryX) ||
                double.IsInfinity(references.MainBeamOuterFaceTowardSecondaryX) ||
                double.IsNaN(references.SecondaryBeamNearEndFaceX) ||
                double.IsInfinity(references.SecondaryBeamNearEndFaceX))
            {
                throw new Exception("节点工程语义引用计算无效，无法继续创建组件。");
            }

            if (references.MainBeamTopFlangeInnerFaceZ <=
                references.MainBeamBottomFlangeInnerFaceZ + EPS)
            {
                throw new Exception("主梁翼缘内侧面的工程语义引用无效。");
            }
        }

        private ConnectionGeometry CalculateConnectionGeometry(
            BeamData d,
            ShearPlateParams p,
            ConnectionFrame frame,
            ConnectionSemanticReferences references)
        {
            ConnectionGeometry g = new ConnectionGeometry();

            StringBuilder layoutMsg = new StringBuilder();

            g.UsedAutoAdjust = p.AutoAdjustGeometry;

            // =========================
            // 1. 板厚方向：V3 起改为节点局部 Y
            // 局部 Y = 0 表示次梁腹板中心面
            // PlateSideSign 控制节点板在腹板哪一侧
            // =========================
            g.PlateY = references.SecondaryBeamWebCenterPlaneY +
                p.PlateSideSign * (d.SecWebThickness / 2.0 + p.PlateThickness / 2.0);
            g.ContactY = references.SecondaryBeamWebCenterPlaneY +
                p.PlateSideSign * (d.SecWebThickness / 2.0);

            // =========================
            // 2. X方向关键位置：V3 起改为节点局部 X
            // 局部 X = 0 暂定为次梁近端 / 主梁外缘附近
            // X 正方向 = 从主梁指向次梁外端
            // =========================
            g.MainFlangeEdgeX = 0.0;

            bool needSecBeamFitting;
            double mainOuterFaceX;
            double rawCutPlaneX;

            g.CutPlaneX = GetAdaptiveSecBeamCutPlaneX(
                d,
                p,
                frame,
                references,
                out needSecBeamFitting,
                out mainOuterFaceX,
                out rawCutPlaneX
            );

            g.NeedSecBeamFitting = needSecBeamFitting;
            g.MainBeamOuterFaceX = mainOuterFaceX;
            g.RawCutPlaneX = rawCutPlaneX;

            if (g.NeedSecBeamFitting)
            {
                layoutMsg.AppendLine(
                    $"次梁端部自适应切割：主梁外表面X={mainOuterFaceX:F1}, " +
                    $"理论切割X={rawCutPlaneX:F1}, 实际切割X={g.CutPlaneX:F1}。"
                );
            }
            else
            {
                layoutMsg.AppendLine(
                    $"次梁端部无需切割：主梁外表面X={mainOuterFaceX:F1}, " +
                    $"理论切割X={rawCutPlaneX:F1}。"
                );
            }


            // 左侧加劲肋是独立零件；右侧加劲肋与连接板是一体零件。
            // 两块板分别止于主梁腹板左右表面，不允许跨过腹板合成一个轮廓。
            g.MainWebCenterX = references.MainBeamWebCenterPlaneX;
            g.LeftStiffenerStartX = g.MainWebCenterX - d.MainBeamWidth / 2.0 +
                p.MainStiffenerFlangeClearance;
            g.LeftStiffenerEndX = g.MainWebCenterX - d.MainWebThickness / 2.0;
            g.RightIntegratedStartX = g.MainWebCenterX + d.MainWebThickness / 2.0;
            g.X0 = g.RightIntegratedStartX;

            // X0 ~ X1 只表示右侧一体板中的满高加劲肋段。
            // 左侧独立加劲肋使用 LeftStiffenerStartX / EndX。
            // 变截面只能从右侧加劲肋结束后开始。
            g.X1 = references.MainBeamOuterFaceTowardSecondaryX -
                p.MainStiffenerFlangeClearance;

            if (g.LeftStiffenerEndX <= g.LeftStiffenerStartX + 10.0)
            {
                throw new Exception(
                    "左侧加劲肋宽度无效，无法创建独立加劲肋。\n" +
                    $"StartX={g.LeftStiffenerStartX:F1}, EndX={g.LeftStiffenerEndX:F1}"
                );
            }

            if (g.X1 <= g.X0 + 10.0)
            {
                throw new Exception(
                    "主梁右侧加劲肋长度无效，无法建立一体变截面板。\n" +
                    $"X0={g.X0:F1}, X1={g.X1:F1}, MainBeamOuterFaceX={g.MainBeamOuterFaceX:F1}"
                );
            }

            // =========================
            // 3. Z方向：加劲段范围，避开主梁翼缘
            // =========================
            double stiffenerHeight = d.MainBeamHeight - 2.0 * d.MainFlangeThickness;

            if (stiffenerHeight <= 0)
            {
                throw new Exception(
                    "主梁腹板净高无效，无法生成一体式节点板。\n" +
                    $"MainBeamHeight={d.MainBeamHeight:F1}, MainFlangeThickness={d.MainFlangeThickness:F1}"
                );
            }

            g.ZStiffTop = references.MainBeamTopFlangeInnerFaceZ;
            g.ZStiffBottom = references.MainBeamBottomFlangeInnerFaceZ;

            // =========================
            // 4. Z向：螺栓布局与连接板高度绑定求解
            // =========================
            if (stiffenerHeight <= 0)
            {
                throw new Exception(
                    "主梁腹板净高无效，无法生成一体式节点板。\n" +
                    $"MainBeamHeight={d.MainBeamHeight:F1}, MainFlangeThickness={d.MainFlangeThickness:F1}"
                );
            }

            BoltZLayoutSolution zSol = SolveBoltZLayout(d, p);

            if (!zSol.Success)
            {
                throw new Exception(zSol.Message);
            }

            g.ConnPlateHeight = zSol.FinalPlateHeight;
            g.ZConnTop = zSol.ZConnTop;
            g.ZConnBottom = zSol.ZConnBottom;

            g.BoltRowCount = zSol.RowCount;
            g.ActualBoltPitchZ = zSol.PitchZ;
            g.ActualBoltEdgeZ = zSol.EdgeZ;

            g.BoltTopLimitZ = zSol.BoltTopLimitZ;
            g.BoltBottomLimitZ = zSol.BoltBottomLimitZ;
            g.BoltAvailableHeight = zSol.BoltAvailableHeight;

            g.BoltGroupHeight = zSol.BoltGroupHeight;
            g.BoltAreaMidZ = zSol.BoltAreaMidZ;
            g.BoltTopZ = zSol.BoltTopZ;
            g.BoltBottomZ = zSol.BoltBottomZ;

            g.BoltTopEdgeZ = zSol.BoltTopEdgeZ;
            g.BoltBottomEdgeZ = zSol.BoltBottomEdgeZ;

            layoutMsg.AppendLine(zSol.Message);

            if (g.BoltTopZ > g.BoltTopLimitZ + EPS || g.BoltBottomZ < g.BoltBottomLimitZ - EPS)
            {
                throw new Exception(
                    "螺栓组超出Z方向可用区域。\n" +
                    $"BoltTopZ={g.BoltTopZ:F1}, BoltTopLimitZ={g.BoltTopLimitZ:F1}\n" +
                    $"BoltBottomZ={g.BoltBottomZ:F1}, BoltBottomLimitZ={g.BoltBottomLimitZ:F1}"
                );
            }

            // =========================
            // 6. X方向：螺栓布局与连接段长度绑定求解
            // =========================
            // 螺栓仅布置在渐变段之后的等高连接板区域，避免落入变截面区。
            g.XTransitionEnd = g.X1 + p.TaperLength;

            BoltXLayoutSolution xSol = SolveBoltXLayout(p, g.XTransitionEnd, g.CutPlaneX);

            if (!xSol.Success)
            {
                throw new Exception(xSol.Message);
            }

            g.BoltColumnCount = xSol.ColumnCount;
            g.ActualBoltPitchX = xSol.PitchX;
            g.ActualBoltEdgeX = xSol.EdgeX;

            g.ConnectionSegmentLength = xSol.FinalConnectionLength;

            // 局部 X：
            // X0 ~ X1 为右侧满高加劲段；X1 ~ XTransitionEnd 为变截面段；
            // XTransitionEnd ~ X2 为次梁等高连接段。
            g.X2 = g.XTransitionEnd + g.ConnectionSegmentLength;

            // 保证连接段至少越过次梁切割面
            double minX2ByCutPlane = g.CutPlaneX + p.MinBoltEdgeX;

            if (g.X2 < minX2ByCutPlane)
            {
                g.X2 = minX2ByCutPlane;
                g.ConnectionSegmentLength = g.X2 - g.XTransitionEnd;
                layoutMsg.AppendLine("连接段长度因次梁切割面位置自动加长。");
            }

            // SolveBoltXLayout 输出的是连接段内部距离，
            // 所以最终螺栓局部 X = XTransitionEnd + 连接段内部 X。
            g.FirstBoltX = g.XTransitionEnd + xSol.FirstBoltXInSegment;
            g.LastBoltX = g.XTransitionEnd + xSol.LastBoltXInSegment;

            g.StiffenerSegmentLength = g.X1 - g.X0;
            g.TaperSegmentLength = g.XTransitionEnd - g.X1;

            g.BoltLeftEdgeX = g.FirstBoltX - g.XTransitionEnd;
            g.BoltRightEdgeX = g.X2 - g.LastBoltX;
            g.BoltEdgeFromCutPlaneX = g.FirstBoltX - g.CutPlaneX;
            g.BoltEndEdgeX = g.X2 - g.LastBoltX;

            layoutMsg.AppendLine(xSol.Message);

            // X方向保险校验
            if (g.FirstBoltX < g.XTransitionEnd + p.MinBoltEdgeX - EPS)
            {
                throw new Exception(
                    "螺栓第一列 X 小于连接段最小边距。\n" +
                    $"FirstBoltX={g.FirstBoltX:F1}, XTransitionEnd={g.XTransitionEnd:F1}, MinBoltEdgeX={p.MinBoltEdgeX:F1}"
                );
            }
            if (g.FirstBoltX < g.CutPlaneX + p.MinBoltEdgeX - EPS)
            {
                throw new Exception(
                    "螺栓第一列 X 小于次梁切割面后最小边距。\n" +
                    $"FirstBoltX={g.FirstBoltX:F1}, CutPlaneX={g.CutPlaneX:F1}, MinBoltEdgeX={p.MinBoltEdgeX:F1}"
                );
            }

            if (g.LastBoltX > g.X2 - p.MinBoltEdgeX + EPS)
            {
                throw new Exception(
                    "螺栓最后一列 X 超出连接段最小边距。\n" +
                    $"LastBoltX={g.LastBoltX:F1}, X2={g.X2:F1}, MinBoltEdgeX={p.MinBoltEdgeX:F1}"
                );
            }

            // =========================
            // 7. 调试字段
            // =========================
            g.FirstBoltZ = g.BoltTopZ;
            g.LastBoltZ = g.BoltBottomZ;

            g.PlateMidZ = (g.ZConnTop + g.ZConnBottom) / 2.0;

            g.BoltLeftEdgeX = g.FirstBoltX - g.XTransitionEnd;
            g.BoltRightEdgeX = g.X2 - g.LastBoltX;
            g.BoltTopEdgeZ = g.ZConnTop - g.BoltTopZ;
            g.BoltBottomEdgeZ = g.BoltBottomZ - g.ZConnBottom;

            ValidateSolvedGeometry(g, p);
            g.LayoutMessage = layoutMsg.ToString();

            return g;
        }

        private void ValidateSolvedGeometry(ConnectionGeometry geometry, ShearPlateParams parameters)
        {
            if (geometry.X0 >= geometry.X1 - EPS ||
                geometry.X1 >= geometry.XTransitionEnd - EPS ||
                geometry.XTransitionEnd >= geometry.X2 - EPS)
            {
                throw new Exception("一体节点板的加劲段、渐变段或连接段长度无效。");
            }

            if (geometry.ZStiffTop <= geometry.ZStiffBottom + EPS ||
                geometry.ZConnTop <= geometry.ZConnBottom + EPS)
            {
                throw new Exception("一体节点板的加劲肋高度或连接板高度无效。");
            }

            if (geometry.FirstBoltX < geometry.XTransitionEnd + EPS ||
                geometry.LastBoltX > geometry.X2 - EPS)
            {
                throw new Exception("螺栓组未完全位于等高连接段，不能创建节点。");
            }

            if (geometry.BoltTopZ > geometry.ZConnTop - parameters.MinBoltEdgeZ + EPS ||
                geometry.BoltBottomZ < geometry.ZConnBottom + parameters.MinBoltEdgeZ - EPS)
            {
                throw new Exception("螺栓组未满足连接板上下最小边距，不能创建节点。");
            }
        }

        // =========================
        // Object Creation
        // =========================

        private Fitting CreateSecBeamFittingByParams(ConnectionGeometry g, ConnectionFrame frame)
        {
            Plane cutPlane = new Plane();

            cutPlane.Origin = ToGlobal(frame, g.CutPlaneX, 0.0, 0.0);

            double axisLength = 1000.0;

            // 目标法向：-frame.AxisX
            // 使用 AxisX = +Z, AxisY = +Y，则 AxisX × AxisY = Z × Y = -X
            cutPlane.AxisX = new Vector(
                frame.AxisZ.X * axisLength,
                frame.AxisZ.Y * axisLength,
                frame.AxisZ.Z * axisLength
            );

            cutPlane.AxisY = new Vector(
                frame.AxisY.X * axisLength,
                frame.AxisY.Y * axisLength,
                frame.AxisY.Z * axisLength
            );

            Fitting fitting = new Fitting();
            fitting.Father = secBeam;
            fitting.Plane = cutPlane;

            if (!fitting.Insert())
            {
                throw new Exception("次梁端部 Fitting 插入失败。");
            }

            return fitting;
        }
        private double GetAdaptiveSecBeamCutPlaneX(
     BeamData d,
     ShearPlateParams p,
     ConnectionFrame frame,
     ConnectionSemanticReferences references,
     out bool needFitting,
     out double mainOuterFaceX,
     out double rawCutX)
        {
            needFitting = true;
            mainOuterFaceX = 0.0;
            rawCutX = p.ErectionGap;

            // 次梁真实近端在节点局部坐标中的 X
            // 注意：整个方法只声明一次，避免 C# 局部变量重名。
            double secNearX = references.SecondaryBeamNearEndFaceX;

            // 如果不启用主梁外表面自适应，则退回简单安装间隙逻辑
            if (!p.AutoCutSecBeamByMainBeamFace)
            {
                rawCutX = p.ErectionGap;

                if (secNearX >= rawCutX - EPS && p.SkipSecBeamFittingIfNoCutNeeded)
                {
                    needFitting = false;
                    return secNearX;
                }

                needFitting = rawCutX > p.MinEffectiveSecBeamCutLength + EPS;
                return rawCutX;
            }

            // V3.8：
            // frame.Origin 是主梁轴线与次梁轴线的理论交点/最近点。
            // MainAxisPointLocalX 通常接近 0。
            // 主梁靠次梁侧外表面 = 主梁轴线点局部X + 主梁半宽。
            mainOuterFaceX = references.MainBeamOuterFaceTowardSecondaryX;

            // 理论切割面 = 主梁外表面 + 安装间隙
            rawCutX = mainOuterFaceX + p.ErectionGap;

            double cutX = rawCutX;

            // 如果次梁真实近端已经在理论切割面外侧，
            // 说明建模时已经贴外皮或已经留了间隙，不需要再切。
            if (secNearX >= rawCutX - EPS)
            {
                if (p.SkipSecBeamFittingIfNoCutNeeded)
                {
                    needFitting = false;

                    // 不创建 Fitting 时，CutPlaneX 代表次梁真实起点。
                    // 后续 X 绑定会从真实端点之后布置螺栓。
                    return secNearX;
                }
            }

            // 如果需要切割，则切到理论切割面
            if (cutX < 0.0)
                cutX = 0.0;

            if (cutX > p.MaxSecBeamCutLength)
                cutX = p.MaxSecBeamCutLength;

            needFitting = cutX > p.MinEffectiveSecBeamCutLength + EPS;

            return cutX;
        }

        private ContourPlate CreateLeftStiffenerByParams(
            ConnectionGeometry g,
            ShearPlateParams p,
            ConnectionFrame frame)
        {
            TeklaPoint p1 = ToGlobal(frame, g.LeftStiffenerStartX, g.PlateY, g.ZStiffTop);
            TeklaPoint p2 = ToGlobal(frame, g.LeftStiffenerEndX, g.PlateY, g.ZStiffTop);
            TeklaPoint p3 = ToGlobal(frame, g.LeftStiffenerEndX, g.PlateY, g.ZStiffBottom);
            TeklaPoint p4 = ToGlobal(frame, g.LeftStiffenerStartX, g.PlateY, g.ZStiffBottom);

            Chamfer topOuterChamfer = new Chamfer(
                p.ChamferSize,
                p.ChamferSize,
                Chamfer.ChamferTypeEnum.CHAMFER_LINE);
            Chamfer bottomOuterChamfer = new Chamfer(
                p.ChamferSize,
                p.ChamferSize,
                Chamfer.ChamferTypeEnum.CHAMFER_LINE);

            ContourPlate plate = new ContourPlate();
            plate.AddContourPoint(new ContourPoint(p1, topOuterChamfer));
            plate.AddContourPoint(new ContourPoint(p2, null));
            plate.AddContourPoint(new ContourPoint(p3, null));
            plate.AddContourPoint(new ContourPoint(p4, bottomOuterChamfer));

            ApplyPlateProperties(plate, p, p.LeftStiffenerName);

            if (!plate.Insert())
            {
                throw new Exception(
                    "左侧加劲肋 Insert() 失败。\n" +
                    $"Profile=PL{p.PlateThickness:F0}, Material={p.PlateMaterial}"
                );
            }

            return plate;
        }

        private ContourPlate CreateIntegratedPlateByParams(ConnectionGeometry g, ShearPlateParams p, ConnectionFrame frame)
        {
            TeklaPoint p1 = ToGlobal(frame, g.X0, g.PlateY, g.ZStiffTop);
            TeklaPoint p2 = ToGlobal(frame, g.X1, g.PlateY, g.ZStiffTop);
            TeklaPoint p3 = ToGlobal(frame, g.XTransitionEnd, g.PlateY, g.ZConnTop);
            TeklaPoint p4 = ToGlobal(frame, g.X2, g.PlateY, g.ZConnTop);
            TeklaPoint p5 = ToGlobal(frame, g.X2, g.PlateY, g.ZConnBottom);
            TeklaPoint p6 = ToGlobal(frame, g.XTransitionEnd, g.PlateY, g.ZConnBottom);
            TeklaPoint p7 = ToGlobal(frame, g.X1, g.PlateY, g.ZStiffBottom);
            TeklaPoint p8 = ToGlobal(frame, g.X0, g.PlateY, g.ZStiffBottom);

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

            ApplyPlateProperties(plate, p, p.PlateName);

            if (!plate.Insert())
            {
                throw new Exception(
                    "一体式节点板 Insert() 失败。\n" +
                    $"Profile=PL{p.PlateThickness:F0}, Material={p.PlateMaterial}"
                );
            }

            return plate;
        }

        private void ApplyPlateProperties(ContourPlate plate, ShearPlateParams p, string name)
        {
            plate.Profile.ProfileString = $"PL{p.PlateThickness:F0}";
            plate.Material.MaterialString = p.PlateMaterial;
            plate.Name = name;
            plate.Class = p.PlateClass;

            plate.Position.Depth = Position.DepthEnum.MIDDLE;
            plate.Position.Plane = Position.PlaneEnum.MIDDLE;
            plate.Position.Rotation = Position.RotationEnum.FRONT;
        }

        private List<BoltArray> CreateBoltsByParams(ConnectionGeometry g, ShearPlateParams p, ContourPlate plate, ConnectionFrame frame)
        {
            List<BoltArray> boltGroups = new List<BoltArray>();

            for (int row = 0; row < g.BoltRowCount; row++)
            {
                // 明确指定每一行的全局 Z 坐标。
                double rowZ = g.BoltTopZ - row * g.ActualBoltPitchZ;

                TeklaPoint firstPos = ToGlobal(frame, g.FirstBoltX, g.PlateY, rowZ);
                double secondX = g.BoltColumnCount > 1
    ? g.FirstBoltX + g.ActualBoltPitchX
    : g.FirstBoltX + 1.0;

                TeklaPoint secondPos = ToGlobal(frame, secondX, g.PlateY, rowZ);

                BoltArray bolts = new BoltArray();

                bolts.PartToBoltTo = plate;
                bolts.PartToBeBolted = secBeam;

                bolts.FirstPosition = firstPos;
                bolts.SecondPosition = secondPos;

                bolts.BoltSize = p.BoltSize;
                bolts.BoltStandard = p.BoltStandard;
                bolts.Tolerance = p.BoltTolerance;

                bolts.BoltType = BoltGroup.BoltTypeEnum.BOLT_TYPE_SITE;
                // Tekla 属性“剪切面中有螺纹”：按节点默认构造设为“是”。
                bolts.ThreadInMaterial = BoltGroup.BoltThreadInMaterialEnum.THREAD_IN_MATERIAL_YES;

                bolts.CutLength = p.BoltCutLength;

                bolts.Position.Depth = Position.DepthEnum.MIDDLE;
                bolts.Position.Plane = Position.PlaneEnum.MIDDLE;
                // 已由节点构造效果确认：螺栓头应位于板的顶面侧。
                bolts.Position.Rotation = Position.RotationEnum.TOP;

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

                // X方向：控制列数。
                for (int col = 0; col < g.BoltColumnCount - 1; col++)
                {
                    bolts.AddBoltDistX(g.ActualBoltPitchX);
                }
                // 重要经验：
                // 不要使用 AddBoltDistY(p.BoltPitchZ) 创建竖向多行。
                // 在当前板面、Rotation 和零件局部坐标组合下，BoltArray 的局部Y方向
                // 不稳定等同于全局Z方向，曾导致最上排或最下排靠近翼缘。
                //
                // 当前采用“每一行单独创建一个 BoltArray”的策略：
                // - 每行的 Z 坐标由 rowZ 显式控制；
                // - 每个 BoltArray 只负责横向列距；
                // - AddBoltDistY(0.0) 仅用于满足 Tekla BoltArray 插入规则。
                bolts.AddBoltDistY(0.0);

                if (!bolts.Insert())
                {
                    throw new Exception(
                        $"第 {row + 1} 行螺栓组 Insert() 失败。\n" +
                        $"rowZ = {rowZ:F1}\n" +
                        $"FirstPosition = ({firstPos.X:F1}, {firstPos.Y:F1}, {firstPos.Z:F1})\n" +
                        $"SecondPosition = ({secondPos.X:F1}, {secondPos.Y:F1}, {secondPos.Z:F1})\n" +
                        $"Bolt = M{p.BoltSize:F0} {p.BoltStandard}, Tolerance={p.BoltTolerance:F1}"
                    );
                }

                boltGroups.Add(bolts);
            }

            return boltGroups;
        }

        private Weld CreateWeldByParams(ContourPlate plate, ShearPlateParams p, string plateRole)
        {
            Weld weld = new Weld();

            weld.MainObject = mainBeam;
            weld.SecondaryObject = plate;

            weld.TypeAbove = BaseWeld.WeldTypeEnum.WELD_TYPE_FILLET;
            weld.SizeAbove = p.WeldSize;

            weld.AroundWeld = p.WeldAround;
            weld.ShopWeld = p.WeldShop;

            if (!weld.Insert())
            {
                throw new Exception(plateRole + "与主梁之间的焊缝 Insert() 失败。");
            }

            return weld;
        }
        private bool TryGetClosestPointsBetweenLines(
    TeklaPoint p1,
    Vector d1,
    TeklaPoint p2,
    Vector d2,
    out TeklaPoint c1,
    out TeklaPoint c2)
        {
            c1 = new TeklaPoint(p1.X, p1.Y, p1.Z);
            c2 = new TeklaPoint(p2.X, p2.Y, p2.Z);

            Vector u = d1.GetNormal();
            Vector v = d2.GetNormal();

            Vector w0 = new Vector(
                p1.X - p2.X,
                p1.Y - p2.Y,
                p1.Z - p2.Z
            );

            double a = u.Dot(u);
            double b = u.Dot(v);
            double c = v.Dot(v);
            double d = u.Dot(w0);
            double e = v.Dot(w0);

            double denom = a * c - b * b;

            if (Math.Abs(denom) < EPS)
            {
                // 两条线接近平行，无法稳定求唯一最近点
                return false;
            }

            double sc = (b * e - c * d) / denom;
            double tc = (a * e - b * d) / denom;

            c1 = new TeklaPoint(
                p1.X + sc * u.X,
                p1.Y + sc * u.Y,
                p1.Z + sc * u.Z
            );

            c2 = new TeklaPoint(
                p2.X + tc * v.X,
                p2.Y + tc * v.Y,
                p2.Z + tc * v.Z
            );

            return true;
        }
        private TeklaPoint MidPoint(TeklaPoint a, TeklaPoint b)
        {
            return new TeklaPoint(
                (a.X + b.X) / 2.0,
                (a.Y + b.Y) / 2.0,
                (a.Z + b.Z) / 2.0
            );
        }

        // =========================
        // Object Management
        // =========================

        private void DeleteObjectIfExists(ModelObject obj)
        {
            if (obj == null) return;

            try
            {
                obj.Delete();
            }
            catch
            {
                // 对象可能已经被手动删除，忽略。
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

            DeleteObjectIfExists(leftStiffenerWeld);
            DeleteObjectIfExists(integratedPlateWeld);
            DeleteObjectIfExists(leftStiffenerPlate);
            DeleteObjectIfExists(integratedPlate);
            DeleteObjectIfExists(secBeamFitting);

            leftStiffenerWeld = null;
            integratedPlateWeld = null;
            leftStiffenerPlate = null;
            integratedPlate = null;
            secBeamFitting = null;
        }

        private string BuildNodeSourceKey(Beam selectedMainBeam, Beam selectedSecBeam)
        {
            return $"MAIN:{selectedMainBeam.Identifier.ID};SEC:{selectedSecBeam.Identifier.ID}";
        }

        private void DeletePreviousConnectionObjects(Model model, string sourceKey)
        {
            HashSet<int> currentObjectIds = GetCurrentConnectionObjectIds();
            ModelObjectEnumerator objects = model.GetModelObjectSelector().GetAllObjects();

            while (objects.MoveNext())
            {
                ModelObject obj = objects.Current as ModelObject;
                if (obj == null || currentObjectIds.Contains(obj.Identifier.ID))
                    continue;

                string toolMark = string.Empty;
                string objectSourceKey = string.Empty;

                if (!obj.GetUserProperty(param.NodeToolMarkProperty, ref toolMark) ||
                    !obj.GetUserProperty(param.NodeSourceProperty, ref objectSourceKey))
                {
                    continue;
                }

                if (toolMark == param.NodeToolMarkValue && objectSourceKey == sourceKey)
                {
                    DeleteObjectIfExists(obj);
                }
            }
        }

        private HashSet<int> GetCurrentConnectionObjectIds()
        {
            HashSet<int> objectIds = new HashSet<int>();

            AddObjectId(objectIds, leftStiffenerPlate);
            AddObjectId(objectIds, integratedPlate);
            AddObjectId(objectIds, leftStiffenerWeld);
            AddObjectId(objectIds, integratedPlateWeld);
            AddObjectId(objectIds, secBeamFitting);

            if (connectionBoltGroups != null)
            {
                foreach (BoltArray boltGroup in connectionBoltGroups)
                {
                    AddObjectId(objectIds, boltGroup);
                }
            }

            return objectIds;
        }

        private void AddObjectId(HashSet<int> objectIds, ModelObject obj)
        {
            if (obj != null && obj.Identifier != null)
            {
                objectIds.Add(obj.Identifier.ID);
            }
        }

        private void MarkCreatedObjects(string nodeId, string sourceKey)
        {
            MarkObject(leftStiffenerPlate, nodeId, sourceKey);
            MarkObject(integratedPlate, nodeId, sourceKey);

            if (connectionBoltGroups != null)
            {
                foreach (BoltArray boltGroup in connectionBoltGroups)
                {
                    MarkObject(boltGroup, nodeId, sourceKey);
                }
            }

            MarkObject(leftStiffenerWeld, nodeId, sourceKey);
            MarkObject(integratedPlateWeld, nodeId, sourceKey);
            MarkObject(secBeamFitting, nodeId, sourceKey);
        }

        private void MarkObject(ModelObject obj, string nodeId, string sourceKey)
        {
            if (obj == null) return;

            try
            {
                obj.SetUserProperty(param.NodeToolMarkProperty, param.NodeToolMarkValue);
                obj.SetUserProperty(param.NodeIdProperty, nodeId);
                obj.SetUserProperty(param.NodeSourceProperty, sourceKey);
                obj.SetUserProperty(param.NodeVersionProperty, param.NodeVersionValue);
            }
            catch
            {
                // 某些对象类型可能不支持用户属性，暂时忽略，不影响建模。
            }
        }

        private void SelectCreatedObjects()
        {
            ArrayList selectedObjects = new ArrayList();

            if (leftStiffenerPlate != null)
                selectedObjects.Add(leftStiffenerPlate);

            if (integratedPlate != null)
                selectedObjects.Add(integratedPlate);

            if (connectionBoltGroups != null)
            {
                foreach (BoltArray boltGroup in connectionBoltGroups)
                {
                    selectedObjects.Add(boltGroup);
                }
            }

            if (leftStiffenerWeld != null)
                selectedObjects.Add(leftStiffenerWeld);

            if (integratedPlateWeld != null)
                selectedObjects.Add(integratedPlateWeld);

            if (secBeamFitting != null)
                selectedObjects.Add(secBeamFitting);

            // 注意：必须使用完整命名空间，避免与 Tekla.Structures.Model.ModelObjectSelector 冲突。
            new Tekla.Structures.Model.UI.ModelObjectSelector().Select(selectedObjects);
        }

        // =========================
        // Debug Message
        // =========================

        private string BuildSuccessMessage(ConnectionGeometry geo, BeamData beamData, ShearPlateParams p)
        {
            StringBuilder sb = new StringBuilder();


            sb.AppendLine("✅ 参数化节点创建完成！");
            sb.AppendLine();

            sb.AppendLine($"节点ID: {currentNodeId}");
            sb.AppendLine($"节点输入标识: {currentNodeSourceKey}");
            sb.AppendLine();

            sb.AppendLine($"节点板厚: {p.PlateThickness:F0}mm");
            sb.AppendLine($"节点板材质: {p.PlateMaterial}");
            sb.AppendLine($"板中心局部Y: {geo.PlateY:F1}");
            sb.AppendLine($"板-腹板接触面局部Y: {geo.ContactY:F1}");
            sb.AppendLine();

            sb.AppendLine($"主梁尺寸: H={beamData.MainBeamHeight:F1}, B={beamData.MainBeamWidth:F1}, tw={beamData.MainWebThickness:F1}, tf={beamData.MainFlangeThickness:F1}");
            sb.AppendLine($"次梁尺寸: H={beamData.SecBeamHeight:F1}, tw={beamData.SecWebThickness:F1}, tf={beamData.SecFlangeThickness:F1}");
            sb.AppendLine();
            sb.AppendLine($"连接段长度: {geo.ConnectionSegmentLength:F1}");
            double boltGroupWidthX = Math.Max(0.0, (geo.BoltColumnCount - 1) * geo.ActualBoltPitchX);

            sb.AppendLine($"螺栓组宽度X: {boltGroupWidthX:F1}");
            sb.AppendLine($"连接段实际长度X: {geo.ConnectionSegmentLength:F1}");
            sb.AppendLine($"切割面后螺栓需求X: {(geo.BoltEdgeFromCutPlaneX + boltGroupWidthX + geo.BoltEndEdgeX):F1}");

            sb.AppendLine($"加劲段长度: {geo.StiffenerSegmentLength:F1}");
            sb.AppendLine($"左侧独立加劲肋局部X范围: [{geo.LeftStiffenerStartX:F1} ~ {geo.LeftStiffenerEndX:F1}]");
            sb.AppendLine($"右侧一体板加劲段局部X范围: [{geo.X0:F1} ~ {geo.X1:F1}]");
            sb.AppendLine($"左右板倒角尺寸: {p.ChamferSize:F1}mm");
            sb.AppendLine($"变截面段局部X范围: [{geo.X1:F1} ~ {geo.XTransitionEnd:F1}]");
            sb.AppendLine($"等高连接段局部X范围: [{geo.XTransitionEnd:F1} ~ {geo.X2:F1}]");
            sb.AppendLine($"次梁切割端局部X: {geo.CutPlaneX:F1}");
            sb.AppendLine($"主梁外表面局部X: {geo.MainBeamOuterFaceX:F1}");
            sb.AppendLine($"理论切割局部X: {geo.RawCutPlaneX:F1}");
            sb.AppendLine($"是否创建次梁Fitting: {(geo.NeedSecBeamFitting ? "是" : "否")}");

            sb.AppendLine();

            sb.AppendLine($"加劲段Z范围: [{geo.ZStiffTop:F1} ~ {geo.ZStiffBottom:F1}]");
            sb.AppendLine($"连接段Z范围: [{geo.ZConnTop:F1} ~ {geo.ZConnBottom:F1}]");
            sb.AppendLine($"连接板高度: {geo.ConnPlateHeight:F1}");
            sb.AppendLine($"螺栓组需求高度: {geo.BoltGroupHeight + 2.0 * geo.ActualBoltEdgeZ:F1}");
            sb.AppendLine();

            sb.AppendLine($"次梁切割端X: {geo.CutPlaneX:F1}");
            sb.AppendLine();

            sb.AppendLine($"螺栓: M{p.BoltSize:F0}  {p.BoltStandard}，剪切面中有螺纹：是");
            sb.AppendLine($"螺栓布置: {geo.BoltColumnCount}列 × {geo.BoltRowCount}行");

            sb.AppendLine($"推荐列距X: {p.BoltPitchX:F0}mm");
            sb.AppendLine($"实际列距X: {geo.ActualBoltPitchX:F1}mm");

            sb.AppendLine($"推荐行距Z: {p.BoltPitchZ:F0}mm");
            sb.AppendLine($"实际行距Z: {geo.ActualBoltPitchZ:F1}mm");

            sb.AppendLine($"推荐X边距: {p.BoltEdgeX:F1}mm");
            sb.AppendLine($"实际X边距-切割面/板端: {geo.BoltEdgeFromCutPlaneX:F1} / {geo.BoltEndEdgeX:F1}mm");
            sb.AppendLine($"螺栓距连接段起点X1: {geo.BoltLeftEdgeX:F1}mm");

            sb.AppendLine($"推荐Z边距: {p.BoltEdgeZ:F1}mm");
            sb.AppendLine($"实际上/下Z边距: {geo.BoltTopEdgeZ:F1} / {geo.BoltBottomEdgeZ:F1}mm");

            sb.AppendLine($"螺栓X范围: [{geo.FirstBoltX:F1} ~ {geo.LastBoltX:F1}]");
            sb.AppendLine($"螺栓Z可用范围: [{geo.BoltTopLimitZ:F1} ~ {geo.BoltBottomLimitZ:F1}]");
            sb.AppendLine($"螺栓实际Z范围: [{geo.BoltTopZ:F1} ~ {geo.BoltBottomZ:F1}]");
            sb.AppendLine($"螺栓可用高度: {geo.BoltAvailableHeight:F1}");
            sb.AppendLine($"螺栓组高度: {geo.BoltGroupHeight:F1}");
            sb.AppendLine();

            if (!string.IsNullOrWhiteSpace(geo.LayoutMessage))
            {
                sb.AppendLine("自适应布局信息:");
                sb.AppendLine(geo.LayoutMessage);
                sb.AppendLine();
            }

            sb.AppendLine($"焊缝尺寸: {p.WeldSize:F0}mm，接触边全焊：{(p.WeldAround ? "是" : "否")}");

            return sb.ToString();
        }
    }
}
