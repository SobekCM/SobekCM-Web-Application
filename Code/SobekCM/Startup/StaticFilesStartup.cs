using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using System;
using System.IO;

namespace SobekCM.Startup
{
    /// <summary> Serves static assets: the standard wwwroot pipeline, plus the legacy IIS-era
    /// content folders that live directly under the project root (no wwwroot), e.g.
    /// SobekCM/design/skins/open/OPEN.css. </summary>
    public static class StaticFilesStartup
    {
        // Legacy IIS-era static content lives directly under the project root (no wwwroot).
        // Map each known asset folder explicitly -- rather than pointing static files at the
        // whole content root -- so bin/, obj/, and the source tree are never exposed over HTTP.
        // config/ is deliberately excluded: it holds sobekcm.config, which has a plaintext DB
        // connection string -- read server-side only, never served.
        private static readonly string[] LegacyContentFolders = { "data", "default", "design", "iipimage", "plugins", "mysobek" };

        public static void Configure(WebApplication app)
        {
            var contentTypeProvider = new FileExtensionContentTypeProvider();
            contentTypeProvider.Mappings[".glsl"] = "application/octet-stream";
            contentTypeProvider.Mappings[".unityweb"] = "application/octet-stream";
            app.UseStaticFiles(new StaticFileOptions
            {
                ContentTypeProvider = contentTypeProvider,
                OnPrepareResponse = ctx =>
                {
                    // 1-day client cache
                    ctx.Context.Response.Headers.CacheControl = "public,max-age=86400";
                }
            });

            foreach (string folder in LegacyContentFolders)
            {
                string physicalPath = Find_Folder(app.Environment.ContentRootPath, folder);
                if (physicalPath != null)
                {
                    app.UseStaticFiles(new StaticFileOptions
                    {
                        FileProvider = new PhysicalFileProvider(physicalPath),
                        RequestPath = "/" + folder,
                        ContentTypeProvider = contentTypeProvider,
                        OnPrepareResponse = ctx =>
                        {
                            ctx.Context.Response.Headers.CacheControl = "public,max-age=86400";
                        }
                    });
                }
            }
        }

        /// <summary> Finds a folder under the content root whatever the case of its name ( on Linux the site's folder may
        /// be named mySobek while requests say /mysobek ) </summary>
        /// <param name="ContentRoot"> The site's folder </param>
        /// <param name="Name"> The folder's name, in lower case </param>
        /// <returns> Full path of the folder, or NULL if there is none </returns>
        private static string Find_Folder(string ContentRoot, string Name)
        {
            string exact = Path.Combine(ContentRoot, Name);
            if (Directory.Exists(exact))
                return exact;

            if (!Directory.Exists(ContentRoot))
                return null;

            foreach (string candidate in Directory.GetDirectories(ContentRoot))
            {
                if (String.Equals(Path.GetFileName(candidate), Name, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
            return null;
        }
    }
}
