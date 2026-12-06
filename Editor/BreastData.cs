using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal static class Data
    {
        internal static string Root
        {
            get
            {
                var path=AssetDatabase.GUIDToAssetPath("bcab1c8802de47b7a526e28e3ba535b1");
                if(string.IsNullOrEmpty(path)) throw new InvalidOperationException("同梱の参照データがありません。Dataフォルダも配置してください。");
                return Path.GetDirectoryName(Path.GetDirectoryName(path)).Replace('\\','/');
            }
        }
        internal static BinaryReader Open(string name)
        {
            var reader=new BinaryReader(new GZipStream(File.OpenRead(Root+"/Data/"+name+".bytes"),CompressionMode.Decompress));
            if(reader.ReadInt32()!=1){reader.Dispose();throw new InvalidDataException("未対応のデータ形式です。");}return reader;
        }
        internal static string Text(BinaryReader r)=>Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        internal static Vector3[] Vectors(BinaryReader r)
        {
            var a=new Vector3[r.ReadInt32()];for(int i=0;i<a.Length;i++)a[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());return a;
        }
        internal static int[] Ints(BinaryReader r){var a=new int[r.ReadInt32()];for(int i=0;i<a.Length;i++)a[i]=r.ReadInt32();return a;}
        internal static Vector3 ToReference(Vector3 v)=>new Vector3(-v.x,-v.z,v.y)*100;
        internal static Vector3 FromReference(Vector3 v)=>new Vector3(-v.x,v.z,-v.y)*.01f;
    }
    internal sealed class Profile
    {
        internal readonly Dictionary<string,Surface> fields=new Dictionary<string,Surface>();
        internal Vector3 leftPeak,rightPeak;
        internal Surface Body=>fields["body"];
        internal Profile()
        {
            using(var r=Data.Open("BreastProfile"))
            {
                int count=r.ReadInt32();
                for(int i=0;i<count;i++)
                {
                    string name=Data.Text(r);var v=Data.Vectors(r);var d=Data.Vectors(r);var t=Data.Ints(r);
                    fields[name]=new Surface(v,t,d);
                    int n=r.ReadInt32();var peaks=new List<Vector3>();
                    for(int k=0;k<n;k++){float w=r.ReadSingle();if(w>=.4f)peaks.Add(v[k]);}
                    if(name=="body")
                    {
                        var a=peaks.Where(x=>x.x<0).OrderBy(x=>x.y).Take(6).ToArray();
                        var b=peaks.Where(x=>x.x>0).OrderBy(x=>x.y).Take(6).ToArray();
                        leftPeak=a.Aggregate(Vector3.zero,(s,x)=>s+x)/a.Length;rightPeak=b.Aggregate(Vector3.zero,(s,x)=>s+x)/b.Length;
                    }
                }
            }
        }
    }
}
