// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace RnoSoft.AstroCore.Links
{
    internal class LinkComparer : IEqualityComparer<LinkKey>, IAlternateEqualityComparer<ReadOnlySpan<byte>, LinkKey>
    {
        private readonly ReadOnlyMemory<byte> _data;

        public LinkComparer()
        {
            _data = default;
        }

        public LinkComparer(ReadOnlyMemory<byte> data)
        {
            _data = data;
        }

        private static int GetHash(ReadOnlySpan<byte> buffer)
        {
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
