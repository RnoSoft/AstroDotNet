// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    internal class NApiParameterException : Exception
    {
        private readonly napi_status _status;

        public NApiParameterException(string message) :
            base(string.IsNullOrWhiteSpace(message) ? "Unexpected napi_status code getting the value for a parameter." : message)
        {
            _status = napi_status.napi_ok;
            return;
        }

        public NApiParameterException(string message, napi_status status) :
            base(string.IsNullOrWhiteSpace(message) ? "Unexpected napi_status code getting the value for a parameter." : message)
        {
            _status = status;
            return;
        }

        public napi_status Status { get { return _status; } }

        public override string ToString()
        {
            if (_status == napi_status.napi_ok)
            {
                return base.Message;
            }
            else
            {
                return $"{base.Message}{Environment.NewLine}    Status = {_status}. ";
            }
        }

    }
}
