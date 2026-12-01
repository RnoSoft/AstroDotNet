// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------


using RnoSoft.AstroCore.Links;
using System.Text;

namespace RnoSoft.AstroDLL.Test
{
    internal class Program
    {
        private const string WebsiteDatabse = @"d://OneDrive/Websites/Database";
        private const string Site = @"https://astro.retirednotout.uk";

        #region Main

        static void Main()
        {
            try
            {
                for (; ; )
                {
                    Console.Clear();
                    Console.WriteLine("Please enter....");
                    Console.WriteLine();
                    Console.WriteLine("    0: Test external links");
                    Console.WriteLine("    1: Test internal links");
                    Console.WriteLine("    E: Exit");

                    string? op = Console.ReadLine();
                    if (op is not null)
                    {
                        switch (op.Trim())
                        {
                            case "0":
                                TestExternalLinks();
                                break;
                            case "1":
                                TestInternalLinks();
                                break;
                            case "e":
                            case "E":
                                return;
                        }
                    }
                }
            }

            catch (Exception ex)
            {
                Console.WriteLine("An unexpected error occured:");
                for (; ; )
                {
                    Console.WriteLine();
                    Console.WriteLine(ex.ToString());
                    if (ex.InnerException is null)
                    {
                        break;
                    }
                    ex = ex.InnerException;
                }
                Console.WriteLine();
                Console.WriteLine();
                Console.Write("Press any key to terminate: ");
                Console.Read();
                return;
            }
        }

        #endregion

        #region Test Links

        private static void TestExternalLinks()
        {
            LoadLinkResult result = Links.LoadLinks(LinkType.External, WebsiteDatabse, "", out Links? linksExternal);
            if (linksExternal is null)
            {
                Console.Write("Failed to load the external links");
                Console.Write(Links.GetLoadLinksResultMessage(result));
                Console.Write("Press return ToolboxItemAttribute continue");
                _ = Console.ReadLine();
            }
            else
            {
                TestLinks(linksExternal);
            }
            return;
        }

        private static void TestInternalLinks()
        {
            LoadLinkResult result = Links.LoadLinks(LinkType.Internal, WebsiteDatabse, Site, out Links? linksInternal);
            if (linksInternal is null)
            {
                Console.Write("Failed to load the internal links");
                Console.Write(Links.GetLoadLinksResultMessage(result));
                Console.Write("Press return ToolboxItemAttribute continue");
                _ = Console.ReadLine();
            }
            else
            {
                TestLinks(linksInternal);
            }
            return;
        }

        private static void TestLinks(Links links)
        {
            Console.Clear();
            Console.WriteLine("Please enter....");
            Console.WriteLine();
            Console.WriteLine("    0: List links");
            Console.WriteLine("    1: Get link for name");
            Console.WriteLine("    E: Exit");

            string? op = Console.ReadLine();
            if (op is not null)
            {
                switch (op.Trim())
                {
                    case "0":
                        ListLinks(links);
                        break;
                    case "1":
                        GetLink(links);
                        break;
                    case "e":
                    case "E":
                        return;
                }
            }
        }

        private static void ListLinks(Links links)
        {
            Console.Clear();
            Console.Write(links.ListLinks());
            Console.Write(Environment.NewLine);
            Console.Write(Environment.NewLine);
            Console.Write("Press return ToolboxItemAttribute continue");
            _ = Console.ReadLine();
        }

        private static void GetLink(Links links)
        {
            Console.Clear();
            Console.Write("Link name : ");
            string? name = Console.ReadLine();
            Console.WriteLine();
            Console.WriteLine();
            ReadOnlySpan<byte> value = links.GetLink(Encoding.UTF8.GetBytes(name!));
            if (value.Length == 0)
            {
                Console.Write("The link does not exist");
            }
            else
            {
                Console.Write(name);
                Console.Write("=");
                Console.Write(Encoding.UTF8.GetString(value));
            }
            Console.Write(Environment.NewLine);
            Console.Write(Environment.NewLine);
            Console.Write("Press return ToolboxItemAttribute continue");
            _ = Console.ReadLine();
        }

        #endregion
    }
}
