using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using TeklaPoint = Tekla.Structures.Geometry3d.Point;

namespace tekla_api
{
    public class ConnectionFrame
    {
        public TeklaPoint Origin;

        public Vector AxisX;
        public Vector AxisY;
        public Vector AxisZ;

        public CoordinateSystem CoordinateSystem;
        public TransformationPlane Plane;

        public string DebugMessage;
        public TeklaPoint SecNearPoint;
        public TeklaPoint SecFarPoint;

        public TeklaPoint MainAxisPointAtNode;
        public TeklaPoint SecAxisPointAtNode;

        public double SecNearPointLocalX;
        public double MainAxisPointLocalX;

    }
}
