using EscPos.NET.Emitters.BaseCommandValues;

namespace EscPos.NET.Emitters
{
    public abstract partial class BaseCommandEmitter : ICommandEmitter
    {
        /* Display Commands */
        public virtual byte[] Clear() => new byte[] { Display.CLR };
    }
}
