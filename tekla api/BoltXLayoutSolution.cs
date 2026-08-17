namespace tekla_api
{
    public class BoltXLayoutSolution
    {
        public bool Success;

        public int ColumnCount;

        public double PitchX;
        public double EdgeX;

        public double BoltGroupWidth;

        public double RequiredConnectionLength;
        public double FinalConnectionLength;

        // 以下 X 是“连接段内部坐标”
        // 也就是相对 X1 的局部距离
        public double FirstBoltXInSegment;
        public double LastBoltXInSegment;

        public double BoltLeftEdgeX;
        public double BoltRightEdgeX;

        public string Message;
    }
}

