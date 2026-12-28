using System;

namespace LlamaCoop
{
    // It's still the host's farm. We just never open a lobby for it.
    internal sealed class OfflineFarm : ILink
    {
        public string Me { get; }
        public string Owner => Me;

        internal OfflineFarm(string owner) { Me=owner; }

        public void Send(string to,byte[] bytes,bool reliable) { }
        public void Poll(Action<string,byte[]> receive) { }
        public void Close(string peer) { }
        public void Dispose() { }
    }
}
