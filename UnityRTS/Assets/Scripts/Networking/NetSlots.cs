using Fusion;

namespace Zvezda
{
    /// <summary>
    /// Lets the pure queue and tech-flag logic (Sim assembly) work on a Fusion NetworkArray&lt;int&gt;. A NetworkArray is a
    /// view onto replicated memory, so writing through this copy changes the networked state.
    /// </summary>
    public readonly struct NetSlots : IIntSlots
    {
        readonly NetworkArray<int> array;

        public NetSlots(NetworkArray<int> array) { this.array = array; }

        public int Length => array.Length;

        public int this[int index]
        {
            get => array.Get(index);
            set => array.Set(index, value);
        }
    }
}
