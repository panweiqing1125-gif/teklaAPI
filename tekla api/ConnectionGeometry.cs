namespace tekla_api
{
    public class ConnectionGeometry
    {
        // 板所在位置
        public double PlateY;
        public double ContactY;
        // X 方向关键位置
        public double MainFlangeEdgeX;
        public double CutPlaneX;
        public double MainWebCenterX;
        public double LeftStiffenerStartX;
        public double LeftStiffenerEndX;
        public double RightIntegratedStartX;
        public double X0;
        // 满高加劲肋在主梁右侧结束的位置。
        public double X1;
        // 加劲肋满高段过渡为连接板高度后的起点。
        public double XTransitionEnd;
        public double X2;
        // Z 方向板轮廓
        public double ZStiffTop;
        public double ZStiffBottom;
        public double ZConnTop;
        public double ZConnBottom;
        public double ConnPlateHeight;
        // 螺栓布置
        public int BoltRowCount;
        public int BoltColumnCount;
        public double FirstBoltX;
        public double FirstBoltZ;
        public double LastBoltX;
        public double LastBoltZ;
        public double PlateMidZ;
        // 螺栓 Z 可用区域
        public double BoltTopLimitZ;
        public double BoltBottomLimitZ;
        public double BoltAvailableHeight;
        // 螺栓实际区域
        public double BoltTopZ;
        public double BoltBottomZ;
        public double BoltGroupHeight;
        public double BoltAreaMidZ;
        // =========================
        // V2 实际采用参数
        // =========================
        public double ActualBoltEdgeX;
        public double ActualBoltEdgeZ;
        public double ActualBoltPitchX;
        public double ActualBoltPitchZ;
        public double ConnectionSegmentLength;
        public double StiffenerSegmentLength;
        public double TaperSegmentLength;
        public double BoltLeftEdgeX;
        public double BoltRightEdgeX;
        public double BoltTopEdgeZ;
        public double BoltBottomEdgeZ;
        public bool UsedAutoAdjust;
        public string LayoutMessage;
        public bool NeedSecBeamFitting;
        public double MainBeamOuterFaceX;
        public double RawCutPlaneX;
        public double BoltEdgeFromCutPlaneX;
        public double BoltEndEdgeX;


    }
}
