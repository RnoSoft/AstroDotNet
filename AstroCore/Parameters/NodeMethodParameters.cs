// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Buffers;

namespace RnoSoft.AstroCore.Parameters
{
    public abstract class NodeMethodParameters : IDisposable
    {
        private bool _disposed = false;
        private byte[] _workArray;

        #region Constructor

        public NodeMethodParameters(int workArrayLength)
        {
            if (workArrayLength <= 0)
            {
                _workArray = [];
            }
            else
            {
                _workArray = ArrayPool<byte>.Shared.Rent(workArrayLength);
            }
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
            {
                return;
            }

            if (disposing)
            {
                if (_workArray.Length > 0)
                {
                    ArrayPool<byte>.Shared.Return(_workArray);
                    _workArray = [];
                }
            }

            // Free unmanaged resources.

            _disposed = true;
        }

        #endregion

        #region Properties

        protected byte[] GetWorkArray()
        {
            return _workArray;
        }

        #endregion

    }
}
