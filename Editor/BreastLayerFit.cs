using System;using System.Linq;using System.Collections.Generic;using UnityEngine;
namespace Wakorie.AddBreastBig {
 internal static class LayerFit {
 internal sealed class Item {internal SkinnedMeshRenderer renderer;internal SkinSpace space;internal Vector3[] original,result;}
 internal sealed class Part {internal Item item;internal int[] ids,tris;internal Surface original;internal Bounds bounds;}
 internal static List<Part> Parts(List<Item> items,Profile profile){
 var parts=new List<Part>();
 foreach(var item in items){
 int n=item.original.Length;var parent=Enumerable.Range(0,n).ToArray();Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));Action<int,int> join=(a,b)=>{a=find(a);b=find(b);if(a!=b)parent[b]=a;};
 var tris=item.renderer.sharedMesh.triangles;
 for(int t=0;t<tris.Length;t+=3){join(tris[t],tris[t+1]);join(tris[t],tris[t+2]);}
 var weld=new Dictionary<Vector3Int,int>();for(int i=0;i<n;i++){var k=Vector3Int.RoundToInt(item.original[i]*10000);int j;if(weld.TryGetValue(k,out j))join(i,j);else weld[k]=i;}
 foreach(var g in Enumerable.Range(0,tris.Length/3).GroupBy(t=>find(tris[t*3]))){var ts=g.SelectMany(t=>new[]{tris[t*3],tris[t*3+1],tris[t*3+2]}).ToArray();var ids=ts.Distinct().ToArray();if(ids.Length<12)continue;var b=new Bounds(item.original[ids[0]],Vector3.zero);foreach(int i in ids)b.Encapsulate(item.original[i]);if(b.max.z<profile.leftPeak.z-20||b.min.z>profile.leftPeak.z+6||b.min.x>16||b.max.x< -16)continue;
 parts.Add(new Part{item=item,ids=ids,tris=ts,original=new Surface(item.original,ts),bounds=b});}
 }
 return parts;
 }

 }
}
