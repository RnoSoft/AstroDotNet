// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

namespace RnoSoft.AstroCore.Links
{
    internal readonly struct LinkKey
    {
        private readonly int _offset;
        private readonly int _length;

        public LinkKey()
        {
            _offset = 0;
            _length = 0;
        }

        internal LinkKey(int offset, int length)
        {
            _offset = offset;
            _length = length;
        }

        internal int Offset { get { return _offset; } }
        internal int Length { get { return _length; } }

        internal ReadOnlySpan<byte> GetLinkKey(ReadOnlyMemory<byte> buffer)
        {
            return buffer.Span.Slice(_offset, _length);
        }
    }
}
