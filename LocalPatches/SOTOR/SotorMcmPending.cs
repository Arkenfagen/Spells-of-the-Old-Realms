using MCM.Abstractions.Base.Global;

namespace SOTOR
{

    internal static class SotorMcmPending
    {
        public static SotorMcmSettings Instance => GlobalSettings<SotorMcmSettings>.Instance;
    }
}
