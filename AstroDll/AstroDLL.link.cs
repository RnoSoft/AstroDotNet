// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Links;
using RnoSoft.AstroCore.Logging;
using System.Buffers;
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
            byte[]? rented = null;

            try
            {
                napi_status status;
                int paramCount = 4;
                nint* argv = stackalloc nint[paramCount];
                Span<nuint> paramLengths = stackalloc nuint[paramCount];
                string message;

                status = GetParameterInfoBufferContainsMany(paramCount, env, info, argv, paramLengths, out nuint bufLength);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll Start(..): unexpected napi_status calling 'GetParameterInfoBufferContainsOneParam(...)'";
                    goto NapiParameterError;
                }

                int o = 0;
                int l = (int)bufLength;
                Span<byte> buf = bufLength <= 512 ? stackalloc byte[l] : (rented = ArrayPool<byte>.Shared.Rent(l));

                nuint m = paramLengths[0];
                int j = (int)m;
                int k = (int)m - 1;
                Span<byte> name = buf[o..j];
                o += j;
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the link name";
                        goto NapiParameterError;
                    }
                }
                name = name[0..k];

                m = paramLengths[1];
                j = (int)m;
                k = (int)m - 1;
                Span<byte> slug = buf[o..j];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[1], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the slug";
                        goto NapiParameterError;
                    }
                }
                slug = slug[0..k];

                ReadOnlySpan<byte> link = links.GetLink(name);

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
                    _buildInfo.WriteByte((byte)',');
                    _buildInfo.Write(slug);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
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
                ThrowErrorBackToNode(env, $"{message}; link type = {type}; napi_status = {status}.");
                return 0;
            }

            catch (Exception ex)
            {
                DateTime dt = Logger.LogException(ex);
                string s = dt.ToString("dd/MMM/yyyy HH:mm:ss.fffffff");
                string m = $"AstroDLL GetLink(), unexpected exception @ {s}{Constants.NewLineUTF8}{ex.Message}";
                ThrowErrorBackToNode(env, ex);
                return 0;
            }

            finally
            {
                if (rented is not null)
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }
        }
    }
}

