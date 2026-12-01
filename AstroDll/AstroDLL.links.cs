// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore.Links;
using RnoSoft.AstroCore;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDLL
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetExternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.External, _linksExternal!);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetInternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.Internal, _linksInternal!);
        }

        private static nint GetLink(nint env, nint info, LinkType type, Links links)
        {
            try
            {
                int pi = -1;
                napi_status status;
                string message;
                int c = 2;
                nuint argc = (nuint)(c);
                nint* argv = stackalloc nint[c];

                status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll GetLink(..): unexpected napi_status calling 'NApi.GetCallbackInfo'";
                    goto NapiParameterError;
                }
                if ((int)argc != c)
                {
                    message = "AstroDll GetLink(..): expecting two arguments, the link name and the slug";
                    goto NapiParameterError;
                }

                nuint m = 0;
                Span<nuint> lengths = stackalloc nuint[c];
                for (int i = 0; i < c; i++)
                {
                    status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                    if (status != napi_status.napi_ok)
                    {
                        pi = i++;
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the length of a parameter";
                        goto NapiParameterError;
                    }
                    len++;
                    lengths[i] = len;
                    if (len > m)
                    {
                        m = len;
                    }
                }

                if (m > 512)
                {
                    message = "AstroDll GetLink(..): the maximum length the link name or slug is 512 Utf8 bytes";
                    goto NapiParameterError;
                }
                Span<byte> buf = stackalloc byte[(int)m];

                m = lengths[0];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the link name";
                        goto NapiParameterError;
                    }
                }
                ReadOnlySpan<byte> name = buf[..((int)m - 1)];

                ReadOnlySpan<byte> link = links.GetLink(name);
                if (link.Length == 0)
                {
                    message = $"AstroDll GetLink(..): the link does not exist; link name = '{Constants.UTF8Encoding.GetString(name)}'";
                    goto NapiParameterError;
                }

                lock (_s_lock)
                {
                    if (type == LinkType.External)
                    {
                        _buildInfo!.Write("link.external:"u8);
                    }
                    else
                    {
                        _buildInfo!.Write("link.internal:"u8);
                    }
                    _buildInfo!.Write(name);
                }

                m = lengths[1];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[1], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the slug";
                        goto NapiParameterError;
                    }
                }
                ReadOnlySpan<byte> slug = buf[..((int)m - 1)];

                lock (_s_lock)
                {
                    _buildInfo.Write(slug);
                    _buildInfo.Flush();
                }

                fixed (byte* p = link)
                {
                    status = NApi.CreateStringUtf8(env, p, (nuint)link.Length, out nint result);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status setting the return value";
                        goto NapiParameterError;
                    }
                    return result;
                }


            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; link type = {type}; napi_status = {status}; parameter_index = {pi}.");
                return 0;
            }

            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, ex);
                return 0;
            }
        }
    }
}

