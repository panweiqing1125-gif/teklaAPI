namespace tekla_api
{
    public class BeamData
    {
        // 当前第一版算法基于全局坐标：
        // X：主梁宽度方向 / 次梁轴向附近
        // Y：板厚方向
        // Z：梁高方向
        // 后续如果支持斜交节点，应改为基于 Beam.GetCoordinateSystem()
        // 和 MatrixFactory 的局部坐标算法。
        public double MainWebX;
        public double SecWebY;

        public double MainBeamWidth;
        public double MainBeamHeight;
        public double MainWebThickness;
        public double MainFlangeThickness;

        public double SecBeamHeight;
        public double SecWebThickness;
        public double SecFlangeThickness;
    }
}
