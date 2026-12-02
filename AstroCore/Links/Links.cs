// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Text;

namespace RnoSoft.AstroCore.Links
{
    public enum LinkType : int
    { 
        Unknown = 0, 
        External, 
        Internal 
    }

    public enum LoadLinkResult : int
    {
        OK = 0,
        LinkTypeInvalid,
        LinkExternalSiteInvalid,
        LinkExternalFileDoesNotExist,
        LinkExternalFileTooLong,
        LinkInternalSiteInvalid,
        LinkInternalFileDoesNotExist,
        LinkInternalFileTooLong,
        LinkDefinitionInvalid
    }

    public sealed class Links
    {
        // -------------------------------------------
        // All code in this class must be thread safe.
        // -------------------------------------------

        public static readonly Links NullLinksExternal = new (LinkType.External);
        public static readonly Links NullLinksInternal = new (LinkType.Internal);

        private readonly string _site;
        private readonly LinkType _type;
        private readonly ReadOnlyMemory<byte> _data;
        private readonly Dictionary<LinkKey, LinkValue> _links;
        private readonly Dictionary<LinkKey, LinkValue>.AlternateLookup<ReadOnlySpan<byte>> _linksAlternateLookup;

        #region Result Messages

        public static string GetLoadLinksResultMessage(LoadLinkResult result)
        {
            switch (result)
            {
                case LoadLinkResult.LinkTypeInvalid:
                    return "The link type must be 'Internal' or 'External'";
                case LoadLinkResult.LinkExternalSiteInvalid:
                    return "The site must start with 'http://' or 'https://' for external links";
                case LoadLinkResult.LinkExternalFileDoesNotExist:
                    return "The external link file does not exist, its path is 'links/external.txt' within the website database directory";
                case LoadLinkResult.LinkExternalFileTooLong:
                    return "The external link file length must not have a length greater than 100,000 bytes.";
                case LoadLinkResult.LinkInternalSiteInvalid:
                    return "The site must start with 'http://' or 'https://' for internal links";
                case LoadLinkResult.LinkInternalFileDoesNotExist:
                    return "The internal link file does not exist, its path is 'links/internal.txt' within the website database directory";
                case LoadLinkResult.LinkInternalFileTooLong:
                    return "The internal link file length must not have a length greater than 100,000 bytes.";
                case LoadLinkResult.LinkDefinitionInvalid:
                    return "Link definitions are one per line; the name is seperated from the link by a semicolon; both values must contain at least one non-space character.";
                default:
                    return $"The load links result enumerator is invalid or not implemented: {result}";
            }
        }

        #endregion

        #region Load Links

        public static LoadLinkResult LoadLinks(LinkType type, string databaseDirectory, string site, out Links links)
        {
            FileStream? fs = null;
            string path;

            try
            {
                switch (type)
                {
                    case LinkType.External:
                        links = NullLinksExternal;
                        if (!(site.StartsWith("https://") || site.StartsWith("http://")))
                        {
                            return LoadLinkResult.LinkExternalSiteInvalid;
                        }
                        path = Path.Combine(databaseDirectory, "links/external.txt");
                        if (!File.Exists(path))
                        {
                            return LoadLinkResult.LinkExternalFileDoesNotExist;
                        }
                        fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan & FileOptions.Asynchronous);
                        if (fs.Length > 100000)
                        {
                            return LoadLinkResult.LinkExternalFileTooLong;
                        }
                        break;

                    case LinkType.Internal:
                        links = NullLinksInternal;
                        if (!(site.StartsWith("https://") || site.StartsWith("http://")))
                        {
                            return LoadLinkResult.LinkInternalSiteInvalid;
                        }
                        path = Path.Combine(databaseDirectory, "links/internal.txt");
                        if (!File.Exists(path))
                        {
                            return LoadLinkResult.LinkInternalFileDoesNotExist;
                        }
                        fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan & FileOptions.Asynchronous);
                        if (fs.Length > 100000)
                        {
                            return LoadLinkResult.LinkInternalFileTooLong;
                        }
                        break;

                    default:
                        links = NullLinksExternal;
                        return LoadLinkResult.LinkTypeInvalid;
                }

                int fl = (int)fs.Length;
                byte[] fd = new byte[fl];
                fs.ReadExactly(fd, 0, fl);
                fs.Close();
                fs = null;
                ReadOnlyMemory<byte> data = fd;
                Dictionary<LinkKey, LinkValue> dict = new(128, new LinkComparer(data));

                int c = 0;
                int bo = 0;
                ReadOnlySpan<byte> work;
                ReadOnlySpan<byte> buff = data.Span;
                for (; ;)
                {
                    c++;
                    int i = buff.IndexOf(Constants.NewLineUTF8.Span);
                    if (i >= 0)
                    {
                       work = buff[0..i];
                    }
                    else
                    {
                        work = buff;
                    }
                    int j = work.IndexOf((byte)';');
                    if (j < 0)
                    {
                        return LoadLinkResult.LinkDefinitionInvalid;
                    }
                    ReadOnlySpan<byte> key = work[..j];
                    int ko = bo;
                    int kl = key.Length;
                    j++;
                    ReadOnlySpan<byte> val = work[j..];
                    int vo = bo + kl + 1;
                    int vl = val.Length;
                    dict.Add(new LinkKey(ko, kl), new LinkValue(vo, vl));
                    if (i >= 0)
                    {
                        i += Constants.NewLineUTF8.Length;
                        bo += i;
                        buff = buff[i..];
                        continue;
                    }
                    break;
                }

                links = new Links(type, site, data, dict);
                return LoadLinkResult.OK;
            }

            finally
            {
                fs?.Dispose();
            }
        }

        #endregion

        #region Constructor

        private Links(LinkType type)
        {
            _type = type;
            _site = "";
            _data = default;
            _links = new Dictionary<LinkKey, LinkValue>(0, new LinkComparer());
            _linksAlternateLookup = _links.GetAlternateLookup<ReadOnlySpan<byte>>();
        }

        private Links(LinkType type, string site, ReadOnlyMemory<byte> data, Dictionary<LinkKey, LinkValue> links)
        {
            _type = type;
            _site = site;
            _data = data;
            _links = links;
            _linksAlternateLookup = _links.GetAlternateLookup<ReadOnlySpan<byte>>();
        }

        #endregion

        #region Properties

        public override string ToString()
        {
            if (_type == LinkType.External)
            {
                return $"External links for '{_site}.";
            }
            else
            {
                return $"Internal links for '{_site}.";
            }
        }

        public override int GetHashCode()
        {
            return ToString().GetHashCode();
        }

        public string Site {  get { return _site; } }

        public LinkType Type { get { return _type; } }

        #endregion

        #region Methods

        public ReadOnlySpan<byte> GetLink(ReadOnlySpan<byte> name)
        {
            if (!_linksAlternateLookup.TryGetValue(name, out LinkValue value))
            {
                return default;
            }
            else
            {
                return value.GetLinkValue(_data);
            }
        }

        public string ListLinks()
        {
            StringBuilder sb = new(4096);

            if (_type == LinkType.External)
            {
                sb.AppendLine("list.external.links.begin:");
            }
            else
            {
                sb.AppendLine("list.internal.links.begin:");
            }

            foreach (KeyValuePair<LinkKey, LinkValue> link in _links)
            {
                string k = Constants.UTF8Encoding.GetString(link.Key.GetLinkKey(_data));
                string v = Constants.UTF8Encoding.GetString(link.Value.GetLinkValue(_data));
                sb.Append(k);
                sb.Append('=');
                sb.Append(v);
                sb.AppendLine();
            }

            sb.AppendLine("list.links.end:");
            return sb.ToString();
        }

        #endregion
    }
}
