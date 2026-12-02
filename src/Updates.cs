using System;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Authentication;
using System.Threading.Tasks;

namespace Bean
{
    static class Updates
    {
        internal static readonly Version Installed = typeof(Updates).Assembly.GetName().Version;
        const string Api = "https://api.github.com/repos/Uncleared/Bean/releases/latest";
        [DataContract] sealed class Release
        {
            [DataMember(Name = "tag_name")] public string Tag { get; set; }
            [DataMember(Name = "assets")] public Asset[] Assets { get; set; }
        }
        [DataContract] sealed class Asset
        {
            [DataMember(Name = "name")] public string Name { get; set; }
        }
        internal static string InstallerUrl(Version version)
        { return "https://github.com/Uncleared/Bean/releases/download/v" + version.ToString(3) + "/Bean-Setup.msi"; }
        internal static Version ReadLatest(Stream json)
        {
            var release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
            Version latest;
            if (release == null || String.IsNullOrEmpty(release.Tag) || !release.Tag.StartsWith("v") ||
                !Version.TryParse(release.Tag.Substring(1), out latest) || latest.Build < 0 || latest.Revision >= 0)
                throw new InvalidDataException("GitHub returned an unexpected release version.");
            if (latest > Installed && (release.Assets == null || !Array.Exists(release.Assets, a => a.Name == "Bean-Setup.msi")))
                throw new InvalidDataException("The new release’s installer is not available yet.");
            return latest;
        }
        internal static async Task<Version> Latest()
        {
            using (var http = new HttpClient(new HttpClientHandler { SslProtocols = SslProtocols.Tls12 }))
            {
                http.Timeout = TimeSpan.FromSeconds(15);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Bean/" + Installed.ToString(3));
                using (var response = await http.GetAsync(Api).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    using (var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        return ReadLatest(body);
                }
            }
        }
    }
}
