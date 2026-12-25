using ThermalInk.Emitters.BaseCommandValues;

namespace ThermalInk.Emitters
{
    public abstract partial class BaseCommandEmitter : ICommandEmitter
    {
        /* Display Commands */
        public virtual byte[] Clear() => new byte[] { Display.CLR };
    }
}
