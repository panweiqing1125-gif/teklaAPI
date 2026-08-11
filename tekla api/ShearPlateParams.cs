namespace tekla_api
{
    public class ShearPlateParams
    {
        // 板参数
        public double PlateThickness = 10.0;
        public double ErectionGap = 15.0;

        // 板所在侧
        // +1 表示 +Y 侧，-1 表示 -Y 侧
        public int PlateSideSign = -1;

        // 一体式节点板几何参数
        public double ConnectionPlateHeightReduction = 100.0;
        public double MainStiffenerFlangeClearance = 5.0;

        // 螺栓参数
        public double BoltSize = 20.0;
        public string BoltStandard = "HS8.8";
        public double BoltTolerance = 2.0;

        // 螺栓布置参数
        public int BoltColumnCount = 2;
        public int MinBoltRowCount = 2;
        public int MaxBoltRowCount = 4;

        public double BoltEdgeX = 45.0;
        public double BoltPitchX = 70.0;

        public double BoltEdgeZ = 50.0;
        public double BoltPitchZ = 80.0;

        // 焊缝
        public double WeldSize = 6.0;

        // 倒角
        public double ChamferSize = 20.0;

        // 螺栓中心距离次梁翼缘内边的最小净距
        public double BoltFlangeClearance = 45.0;

    }
}
