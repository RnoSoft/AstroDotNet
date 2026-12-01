// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Text;

namespace RnoSoft.AstroCore
{
    public static class Constants
    {
        public readonly static UTF8Encoding UTF8Encoding = new(false, true);
        public readonly static ReadOnlyMemory<byte> NewLineUTF8 = UTF8Encoding.GetBytes(Environment.NewLine);
    }
}
