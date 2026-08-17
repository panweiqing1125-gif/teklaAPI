namespace tekla_api
{
    public class BoltZLayoutSolution
    {
        // 是否求解成功
        public bool Success;
        // 最终采用螺栓行数
        public int RowCount;
        // 最终采用行距
        public double PitchZ;
        // 最终采用上下边距
        public double EdgeZ;
        // 螺栓组高度
        public double BoltGroupHeight;
        // 按螺栓布局反推所需连接板高度
        public double RequiredPlateHeight;
        // 梁截面允许的最大连接板高度
        public double MaxPlateHeight;
        // 最终连接板高度
        public double FinalPlateHeight;
        // 连接板局部 Z 范围
        public double ZConnTop;
        public double ZConnBottom;
        // 螺栓可用区域
        public double BoltTopLimitZ;
        public double BoltBottomLimitZ;
        public double BoltAvailableHeight;
        // 螺栓实际区域
        public double BoltTopZ;
        public double BoltBottomZ;
        public double BoltAreaMidZ;
        // 实际上下边距
        public double BoltTopEdgeZ;
        public double BoltBottomEdgeZ;
        // 消息
        public string Message;
    }
}

