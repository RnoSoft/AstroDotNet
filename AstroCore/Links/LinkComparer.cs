// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace RnoSoft.AstroCore.Links
{
    internal sealed class LinkComparer : IEqualityComparer<LinkKey>, IAlternateEqualityComparer<ReadOnlySpan<byte>, LinkKey>
    {
        // -------------------------------------------
        // All code in this class must be thread safe.
        // -------------------------------------------

        private readonly ReadOnlyMemory<byte> _data;

        internal LinkComparer()
        {
            _data = default;
        }

        internal LinkComparer(ReadOnlyMemory<byte> data)
        {
            _data = data;
        }

        private static int GetHash(ReadOnlySpan<byte> buffer)
        {
            // This needs more research.
            int h = 17;
            for (int i = 0, l = buffer.Length; i < l; i++)
            {
                h = h * 31 + buffer[i];
            }
            return h;
        }

        // -------------------------------------------------------
        // IAlternateEqualityComparer<ReadOnlySpan<byte>, LinkKey>
        // -------------------------------------------------------

        public LinkKey Create(ReadOnlySpan<byte> alternate)
        {
            throw new NotImplementedException("IAlternateEqualityComparer<ReadOnlySpan<byte>, LinkKey>.Create(...) has not been implemented.");
        }

        public bool Equals(ReadOnlySpan<byte> alternate, LinkKey y)
        {
            return MemoryExtensions.SequenceEqual(alternate, _data.Span.Slice(y.Offset, y.Length));
        }

        public int GetHashCode(ReadOnlySpan<byte> alternate)
        {
            return GetHash(alternate);
        }

        // --------------------------
        // IEqualityComparer<LinkKey>
        // --------------------------

        public bool Equals(LinkKey x, LinkKey y)
        {
            return MemoryExtensions.SequenceEqual(_data.Span.Slice(x.Offset, x.Length), _data.Span.Slice(y.Offset, y.Length));
        }

        public int GetHashCode([DisallowNull] LinkKey v)
        {
            return GetHash(_data.Span.Slice(v.Offset, v.Length));
        }
    }
}
