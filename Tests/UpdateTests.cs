using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private static void UpdateAssert(bool condition, string title)
        {
            if (!condition) throw new Exception(title);
            Console.WriteLine("OK " + title);
        }
        private static string Hash(byte[] bytes)
        {
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        private static byte[] Metadata(string version, byte[] bytes)
        {
            var baseUrl = Updates.Home + "/releases/download/" + version + "/";
            var release = new ReleaseInfo {Tag=version,Assets=new[]{
                new ReleaseAsset{Name=Updates.Setup,Url=baseUrl+Updates.Setup,Size=bytes.Length,Digest="sha256:" + Hash(bytes)},
                new ReleaseAsset{Name=Updates.Signature,Url=baseUrl+Updates.Signature,Size=384}
            }};
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(ReleaseInfo)).WriteObject(ms,release);
                return ms.ToArray();
            }
        }

        public static void VerifySetup(string location)
        {
            var prior = new Version(1,2,0);
            byte[] tested = File.ReadAllBytes(Path.Combine(location,Updates.Setup));
            byte[] proof = File.ReadAllBytes(Path.Combine(location,Updates.Signature));
            var info = Metadata("v" + Updates.Current, tested);
            var entry = Updates.Parse(info,prior);
            UpdateAssert(entry.Verify(tested,proof,Updates.PublicKey()),"release signed with embedded public key");
            UpdateAssert(Updates.Parse(info,Updates.Current) == null,"no update loop on current version");
            proof[0] ^= 1;
            UpdateAssert(!entry.Verify(tested,proof,Updates.PublicKey()),"corrupt release signature refused");
        }

        public static void VerifyPublished(string location)
        {
            var published = Updates.Check(new Version(1,2,0));
            UpdateAssert(published != null && published.Tag == "v" + Updates.Current, "published upgrade from previous version");
            var download = published.Download();
            UpdateAssert(Hash(download) == Hash(File.ReadAllBytes(Path.Combine(location,Updates.Setup))), "verified public installer matches local build");
            UpdateAssert(Updates.Check(Updates.Current) == null, "public check reports current version");
        }

        internal static void VerifyFeed(string previousPackage)
        {
            var published = Updates.Check(new Version(1,2,0));
            UpdateAssert(published != null && Hash(published.Download()) == Hash(File.ReadAllBytes(previousPackage)), "live TLS and signed GitHub download");
        }

        public void VerifyUpdates()
        {
            UpdateAssert((int)System.Net.ServicePointManager.SecurityProtocol == 0, "updater uses Windows TLS defaults");
            byte[] data = Encoding.UTF8.GetBytes("Nabiz inert setup test");
            string tag = "v1.10.0";
            byte[] metadata = Metadata(tag,data);
            var next = Updates.Parse(metadata,Updates.Current);
            UpdateAssert(next != null && next.Tag == tag,"update numerical version order");
            UpdateAssert(Updates.Parse(Metadata("v1.2.0",data),Updates.Current) == null &&
                Updates.Parse(Metadata("v"+Updates.Current,data),Updates.Current)==null,"update rejects equal and older versions");
            var body = Encoding.UTF8.GetString(metadata);
            Func<string,bool> rejected = delegate(string value)
            {
                try { Updates.Parse(Encoding.UTF8.GetBytes(value),Updates.Current); return false; }
                catch (InvalidDataException) { return true; }
            };
            UpdateAssert(rejected(body.Replace("\"draft\":false","\"draft\":true")) &&
                rejected(body.Replace("\"prerelease\":false","\"prerelease\":true")), "update excludes drafts and previews");
            UpdateAssert(rejected(body.Replace(tag,"v1.10.0-alpha")) && rejected(body.Replace(tag,"v1.10.0/other")), "strict version tags");
            UpdateAssert(rejected(body.Replace("github.com","invalid.example")) && rejected(body.Replace("fatihcvs","other")), "fixed update origin");
            UpdateAssert(rejected(body.Replace("Nabiz-Setup.sig","other.sig")) && rejected(body.Replace("sha256:","sha1:")),
                "update requires signature and digest");
            UpdateAssert(rejected(body.Replace("\"size\":" + data.Length, "\"size\":99999999")), "oversized update rejected");
            UpdateAssert(!Updates.AllowedRedirect(new Uri("http://release-assets.githubusercontent.com/probe")) &&
                !Updates.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com.example.org/")) &&
                !Updates.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com:77/")) &&
                Updates.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com/download/")), "limited HTTPS asset redirects");
            using (var test = new RSACryptoServiceProvider(3072, new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey}))
            {
                string key = test.ToXmlString(false);
                byte[] signature = test.SignData(Encoding.UTF8.GetBytes("Nabiz\n"+tag+"\n"+Hash(data)), CryptoConfig.MapNameToOID("SHA256"));
                UpdateAssert(next.Verify(data,signature,key), "update detached signature");
                UpdateAssert(!next.Verify(data,signature,Updates.PublicKey()), "untrusted update signer refused");
                var changed = (byte[])data.Clone();
                changed[0]++;
                UpdateAssert(!next.Verify(changed,signature,key) && !next.Verify(new byte[1],signature,key),"changed and truncated update rejected");
                UpdateAssert(!Updates.Parse(Metadata("v1.11.0",data),Updates.Current).Verify(data,signature,key),"update signature binds version");
            }
            Navigate(5);
            var option = Controls<CheckBox>(content).Single();
            option.IsChecked = false;
            option.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            UpdateAssert(!automatic && !AutoEnabled() && !updateClock.IsEnabled, "automatic checks opt-out persisted");
            offered = next;
            updateState = UpdateState.Ready;
            DrawUpdateNotice();
            var panel = (StackPanel)Window.FindName("UpdateNotice");
            foreach (int i in new[] { 0,2,3,4,1 })
            {
                ChangeLanguage(i);
                Picture("notice-"+L.Codes[i],974,664);
                if(ActionButton(panel,L.T("Update now")) == null || !Controls<TextBlock>(panel).Any(t=>t.Text.Contains(tag)))
                    throw new Exception("Notice translation");
            }
            UpdateAssert(PendingSetup == null && !downloading,"five localized notices without automatic download");
            ActionButton(panel,L.T("Later")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            UpdateAssert(panel.Children.Count==0 && PendingSetup==null && dismissed,"dismiss update without installing");
            offered = null;
            updateState = UpdateState.Idle;
            Navigate(0);
        }
    }
}
