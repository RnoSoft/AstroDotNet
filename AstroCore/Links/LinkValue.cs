// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

namespace RnoSoft.AstroCore.Links
{
    internal readonly struct LinkValue
    {
        private readonly int _offset;
        private readonly int _length;

        public LinkValue()
        {
            _offset = 0;
            _length = 0;
        }

        public LinkValue(int offset, int length)
        {
            _offset = offset;
            _length = length;
        }

        public int Offset { get { return _offset; } }
        public int Length { get { return _length; } }

        public ReadOnlySpan<byte> GetLinkValue(ReadOnlyMemory<byte> buffer)
        {
            return buffer.Span.Slice(_offset, _length);
        }
    }
}
