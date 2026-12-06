using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Wakorie.AddBreastBig
{
    [InitializeOnLoad]
    internal static class BreastUpdater
    {
        const string Repository="wako-VRChat/AddBreastBig";
        const string AssetName="AddBreastBig.zip";
        [Serializable] internal class VersionInfo { public string version; public string repository; }
        [Serializable] class Release { public string tag_name; public bool draft; public bool prerelease; public ReleaseAsset[] assets; }
        [Serializable] class ReleaseAsset { public string name; public string browser_download_url; public string digest; }
        static UnityWebRequest request;
        static Action<UnityWebRequest> completed;
        static Release latest;
        static bool checkedOnce;
        internal static string Status { get; private set; }="";
        internal static bool Busy=>request!=null;
        internal static string CurrentVersion
        {
            get { try { return JsonUtility.FromJson<VersionInfo>(File.ReadAllText(Data.Root+"/version.json")).version; } catch { return "不明"; } }
        }
        internal static string LatestVersion=>latest==null?(Busy?"確認中…":"未確認"):latest.tag_name.TrimStart('v');
        internal static bool HasUpdate=>latest!=null&&ParseVersion(latest.tag_name)>ParseVersion(CurrentVersion);
        internal static Version ParseVersion(string value)
        {
            Version result;
            if(!Version.TryParse((value??"").TrimStart('v'),out result))throw new InvalidDataException("バージョン番号を確認できません。");
            return result;
        }
        static BreastUpdater(){AssemblyReloadEvents.beforeAssemblyReload+=Cancel;EditorApplication.quitting+=Cancel;}
        internal static void CheckOnce(){if(!checkedOnce){checkedOnce=true;Check();}}
        internal static void Check()
        {
            if(Busy)return;
            Status="最新バージョンを確認しています。";
            Start("https://api.github.com/repos/"+Repository+"/releases/latest",r=>
            {
                var release=JsonUtility.FromJson<Release>(r.downloadHandler.text);
                if(release==null||release.draft||release.prerelease)throw new InvalidDataException("安定版のReleaseが見つかりません。");
                ParseVersion(release.tag_name);latest=release;
                Status=HasUpdate?"新しいバージョンがあります。":"最新バージョンです。";
            });
        }
        internal static void Update()
        {
            if(Busy||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling)return;
            if(latest==null){Check();return;}
            if(!HasUpdate){Check();return;}
            var asset=latest.assets?.SingleOrDefault(a=>a.name==AssetName);
            if(asset==null){Status="Releaseに更新ファイルがありません。";return;}
            var uri=new Uri(asset.browser_download_url);
            if(uri.Scheme!="https"||uri.Host!="github.com"||!uri.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal))
            {Status="更新ファイルの公開先が一致しません。";return;}
            string version=latest.tag_name.TrimStart('v');
            Status="更新ファイルをダウンロードしています…";
            Start(uri.AbsoluteUri,r=>
            {
                byte[] bytes=r.downloadHandler.data;
                if(!string.IsNullOrEmpty(asset.digest))
                {
                    using(var sha=SHA256.Create())
                    {
                        string actual="sha256:"+BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                        if(actual!=asset.digest)throw new InvalidDataException("ダウンロードの検証に失敗しました。");
                    }
                }
                Install(bytes,Data.Root,version);
                Status="更新が完了しました。スクリプトを再読み込みします。";
                AssetDatabase.Refresh();
            });
        }
        static void Start(string url,Action<UnityWebRequest> done)
        {
            request=UnityWebRequest.Get(url);request.timeout=120;
            request.SetRequestHeader("User-Agent","AddBreastBig-Unity");
            request.SetRequestHeader("Accept","application/vnd.github+json");
            completed=done;request.SendWebRequest();EditorApplication.update+=Poll;
        }
        static void Poll()
        {
            if(request==null||!request.isDone)return;
            var r=request;var done=completed;request=null;completed=null;EditorApplication.update-=Poll;
            try
            {
                if(r.result!=UnityWebRequest.Result.Success)throw new IOException("通信に失敗しました（"+r.responseCode+"）。接続を確認して再試行してください。");
                done(r);
            }
            catch(Exception e){Status=e.Message;Debug.LogWarning("[Add_BreastBig] "+e.Message);}
            finally{r.Dispose();Repaint();}
        }
        static void Cancel(){EditorApplication.update-=Poll;if(request!=null){request.Abort();request.Dispose();request=null;}completed=null;}
        static void Repaint(){foreach(var window in Resources.FindObjectsOfTypeAll<AddBreastBigWindow>())window.Repaint();}

        // Only shipped addon files can be written. Generated meshes and all scene assets stay intact.
        internal static Dictionary<string,byte[]> ReadPackage(byte[] bytes,string expectedVersion)
        {
            var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);long total=0;
            using(var memory=new MemoryStream(bytes))using(var zip=new ZipArchive(memory,ZipArchiveMode.Read))
            foreach(var entry in zip.Entries)
            {
                string name=entry.FullName;
                if(name.EndsWith("/"))continue;
                if(name.Contains("\\")||name.StartsWith("/")||name.Split('/').Any(p=>p==".."||p=="."||p.Contains(":")))throw new InvalidDataException("不正な更新ファイル名です。");
                bool allowed=name.StartsWith("Editor/",StringComparison.Ordinal)||name.StartsWith("Data/",StringComparison.Ordinal)
                    ||new[]{"Editor.meta","Data.meta","version.json","version.json.meta","README.md","README.md.meta"}.Contains(name);
                if(!allowed)throw new InvalidDataException("更新対象外のファイル: "+name);
                total+=entry.Length;if(total>100*1024*1024||files.Count>500)throw new InvalidDataException("更新ファイルが大きすぎます。");
                using(var input=entry.Open())using(var output=new MemoryStream()){input.CopyTo(output);files.Add(name,output.ToArray());}
            }
            foreach(string required in new[]{"version.json","Editor/AddBreastBigWindow.cs","Editor/BreastUpdater.cs","Data/BodyBase.bytes","Data/BreastProfile.bytes","Data/BreastProfile.bytes.meta"})
                if(!files.ContainsKey(required))throw new InvalidDataException("更新ファイルに不足があります: "+required);
            var info=JsonUtility.FromJson<VersionInfo>(System.Text.Encoding.UTF8.GetString(files["version.json"]));
            if(info==null||info.version!=expectedVersion||info.repository!=Repository)throw new InvalidDataException("更新ファイルのバージョン・公開先が一致しません。");
            return files;
        }
        internal static void Install(byte[] bytes,string root,string version)
        {
            var files=ReadPackage(bytes,version);string fullRoot=Path.GetFullPath(root);
            string backup=Path.GetFullPath("Library/AddBreastBig/Backup/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));
            var written=new List<string>();var old=new Dictionary<string,byte[]>();
            foreach(var pair in files)
            {
                string path=Path.Combine(fullRoot,pair.Key);old[path]=File.Exists(path)?File.ReadAllBytes(path):null;
                if(old[path]!=null){string b=Path.Combine(backup,pair.Key);Directory.CreateDirectory(Path.GetDirectoryName(b));File.WriteAllBytes(b,old[path]);}
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach(var pair in files)
                {
                    string path=Path.Combine(fullRoot,pair.Key);Directory.CreateDirectory(Path.GetDirectoryName(path));written.Add(path);File.WriteAllBytes(path,pair.Value);
                }
            }
            catch
            {
                foreach(string path in written){if(old[path]==null){if(File.Exists(path))File.Delete(path);}else File.WriteAllBytes(path,old[path]);}
                throw;
            }
            finally{AssetDatabase.StopAssetEditing();}
        }
    }
}
