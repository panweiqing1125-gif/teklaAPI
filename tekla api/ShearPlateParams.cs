namespace tekla_api
{
    public class ShearPlateParams
    {
        // 板参数
        public double PlateThickness = 10.0;
        public string PlateMaterial = "Q235B";
        public string PlateName = "右侧一体式节点板";
        public string LeftStiffenerName = "左侧加劲肋";
        public string PlateClass = "3";
        // 安装间隙
        public double ErectionGap = 15.0;
        // 板所在侧：+1 表示 +Y 侧，-1 表示 -Y 侧
        public int PlateSideSign = -1;
        // 一体式节点板几何参数
        public double ConnectionPlateHeightReduction = 100.0;
        public double MainStiffenerFlangeClearance = 5.0;
        // 主梁侧满高加劲肋向次梁侧连接板高度过渡的水平长度。
        // 设为 0 时保留旧版垂直台阶；推荐保持正值形成一体变截面。
        public double TaperLength = 100.0;
        // 螺栓参数
        public double BoltSize = 20.0;
        public string BoltStandard = "HS8.8";
        public double BoltTolerance = 2.0;
        // SITE / WORKSHOP 当前先在 Builder 中固定为 SITE
        public double BoltCutLength = 100.0;
        // 螺栓布置参数
        public int BoltColumnCount = 2;
        public int MinBoltRowCount = 2;
        public int MaxBoltRowCount = 4;
        public double BoltEdgeX = 45.0;
        public double BoltPitchX = 70.0;
        public double BoltEdgeZ = 50.0;
        public double BoltPitchZ = 80.0;
        // 螺栓中心距离次梁翼缘内边的最小净距
        public double BoltFlangeClearance = 45.0;
        // V2 自适应几何参数
        // 是否允许程序自动调整边距、间距、行数和板尺寸
        public bool AutoAdjustGeometry = true;
        // 是否允许小梁/极限空间下降为 1 行螺栓
        // 注意：这只是几何允许，后续结构校核可再判断是否接受
        public bool AllowSingleBoltRow = true;
        // X方向最小螺栓边距
        public double MinBoltEdgeX = 30.0;
        // Z方向最小螺栓边距
        public double MinBoltEdgeZ = 30.0;
        // X方向最小列距
        public double MinBoltPitchX = 55.0;
        // Z方向最小行距
        public double MinBoltPitchZ = 55.0;
        // 连接段最小长度，避免板伸出部分过短不好施工
        public double MinConnectionSegmentLength = 160.0;
        // 连接段最小高度，适配小梁时仍保持最小可制造高度
        public double MinConnPlateHeight = 100.0;
        // 是否优先让螺栓组在连接段内居中
        public bool CenterBoltGroupInConnectionSegment = true;
        // 是否优先让螺栓组在Z向可用区域居中
        public bool CenterBoltGroupInAvailableHeight = true;
        // 板伸出连接段允许自动增加的最大值，防止异常参数导致板特别长
        public double MaxAutoConnectionSegmentLength = 400.0;
        // 连接板高度允许自动增加到次梁高度的比例
        // 1.0 表示最多接近次梁全高，扣除翼缘净距由算法控制
        public double MaxConnPlateHeightRatioToSecBeam = 0.95;
        // 推荐螺栓行数，算法优先采用这个值
        public int PreferredBoltRowCount = 3;
        // 是否允许自动增加行数
        // 工程节点建议默认 false，避免 3 行被自动变 4 行
        public bool AllowAutoIncreaseBoltRows = false;
        // 是否允许空间不足时减少行数
        public bool AllowAutoDecreaseBoltRows = true;
        // 是否允许为了保留推荐行数而压缩行距
        public bool AllowCompressBoltPitchZ = true;
        // =========================
        // V3.6 约束绑定参数
        // =========================

        // 连接板高度是否绑定螺栓布置
        public bool BindPlateHeightToBoltLayout = true;

        // 连接板高度模式：
        // true  = 紧凑模式：按螺栓组 + 边距反推板高
        // false = 尽量使用梁高：接近旧逻辑
        public bool CompactPlateHeightByBoltLayout = true;

        // 用户指定行数是否强制执行
        // true  = 放不下就报错
        // false = 放不下允许自动减行
        public bool ForceBoltRowCount = false;
            // 连接板高度紧凑时，额外最小余量
            // 一般先设 0，后续如果需要美观可设 10~20
public double CompactPlateExtraHeight = 0.0;
        // 空间不足时是否允许优先减小 Z 边距
        public bool AllowReduceBoltEdgeZ = true;
        // =========================
        // V3.6-X 连接段长度绑定参数
        // =========================

        // 连接段长度是否绑定螺栓布置
        public bool BindPlateLengthToBoltLayout = true;

        // 连接段长度模式：
        // true  = 紧凑模式：按螺栓组 + 左右边距反推连接段长度
        // false = 接近旧逻辑，至少采用 MinConnectionSegmentLength
        public bool CompactPlateLengthByBoltLayout = true;

        // 用户指定列数是否强制执行
        // 一般建议 true，避免 2 列自动变 1 列
        public bool ForceBoltColumnCount = true;

        // 是否允许自动减少螺栓列数
        // 工程上一般不建议自动减少列数
        public bool AllowAutoDecreaseBoltColumns = false;

        // 是否允许自动增加螺栓列数
        // 当前先保留参数，默认 false
        public bool AllowAutoIncreaseBoltColumns = false;

        // 是否允许压缩 X 向列距
        public bool AllowCompressBoltPitchX = true;

        // 是否允许减小 X 向边距
        public bool AllowReduceBoltEdgeX = true;

        // 连接段长度紧凑时的额外余量
        // 一般先设 0，需要美观时可设 10~20
        public double CompactPlateExtraLength = 0.0;
        // =========================
        // V3.7-Fitting 次梁端部自适应切割
        // =========================

        // 是否根据主梁外表面自动计算次梁切割位置
        public bool AutoCutSecBeamByMainBeamFace = true;

        // 当次梁端点已经在主梁外侧且已有足够间隙时，是否跳过 Fitting
        public bool SkipSecBeamFittingIfNoCutNeeded = true;
       
        // 最小有效切割长度。
        // 如果计算出来的 CutPlaneX 小于该值，可以认为不需要切割。
        // 注意：不要设成 15，否则“已经留好间隙”的情况还会被强制切。
        // 推荐 0 或 1。
        public double MinEffectiveSecBeamCutLength = 1.0;
       
        // 最大切割长度，防止异常模型把次梁切太多
        public double MaxSecBeamCutLength = 400.0;

        // 焊缝参数
        public double WeldSize = 6.0;
        // 默认将节点板与主梁的接触边全部施焊。
        public bool WeldAround = true;
        public bool WeldShop = true;
        // 倒角参数
        public double ChamferSize = 20.0;
        // 自动生成对象标记
        public string NodeToolMarkProperty = "AUTO_NODE_TOOL";
        public string NodeToolMarkValue = "SHEAR_PLATE_V1";
        public string NodeIdProperty = "AUTO_NODE_ID";
        // 用输入主梁/次梁的稳定角色组合标识同一节点实例，供重新生成时替换旧对象。
        public string NodeSourceProperty = "AUTO_NODE_SOURCE";
        public string NodeVersionProperty = "AUTO_NODE_VERSION";
        public string NodeVersionValue = "SHEAR_PLATE_V1_11";
        public bool ReplaceExistingNodeForSameInputs = true;
        // 外部工具直接建模时需要提交；PluginBase.Run 内由 Tekla 管理事务，必须关闭。
        public bool CommitModelChanges = true;
        // 是否生成后弹出调试信息
        public bool ShowDebugMessage = true;
        // 是否生成后高亮对象
        public bool SelectCreatedObjects = true;
    }
}
