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

        public LinkKey(int offset, int length)
        {
            _offset = offset;
            _length = length;
        }

        public int Offset { get { return _offset; } }
        public int Length { get { return _length; } }

        public ReadOnlySpan<byte> GetLinkKey(ReadOnlyMemory<byte> buffer)
        {
            return buffer.Span.Slice(_offset, _length);
        }
    }
}
