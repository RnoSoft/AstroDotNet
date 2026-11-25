// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Runtime.InteropServices;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    internal static partial class NApi
    {
        [LibraryImport("node", EntryPoint = "napi_throw_error")]
        internal static partial napi_status ThrowError(nint env, byte* code, byte* msg);

        [LibraryImport("node", EntryPoint = "napi_create_function")]
        internal static partial napi_status CreateFunction(nint env, byte* utf8name, nuint length, delegate* unmanaged[Cdecl]<nint, nint, nint> cb, nint data, out nint result);

        [LibraryImport("node", EntryPoint = "napi_set_named_property")]
        internal static partial napi_status SetNamedProperty(nint env, nint obj, byte* utf8name, nint value);





        [LibraryImport("node", EntryPoint = "napi_get_cb_info")]
        internal static partial napi_status GetCallbackInfo(nint env, nint cbinfo, nuint* argc, nint* argv, nint* thisArg, nint* data);

        [LibraryImport("node", EntryPoint = "napi_get_value_string_utf8")]
        internal static partial napi_status GetValueStringUtf8(nint env, nint value, byte* buf, nuint bufsize, out nuint result);

        [LibraryImport("node", EntryPoint = "napi_create_string_utf8")]
        internal static partial napi_status CreateStringUtf8(nint env, byte* str, nuint length, out nint result);

        [LibraryImport("node", EntryPoint = "napi_get_value_double")]
        internal static partial napi_status GetValueDouble(nint env, nint value, out double result);

        [LibraryImport("node", EntryPoint = "napi_create_double")]
        internal static partial napi_status CreateDouble(nint env, double value, out nint result);

    }
}
