using System;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEditor;
namespace Wakorie.AddBreastBig {
 internal static class EdgeFit {
 internal static int Resolve(List<LayerFit.Item> items,Action<string> log){
 var parts=LayerFit.Parts(items,new Profile());
 var groups=new List<(LayerFit.Item item,int[] ids)>();var map=items.ToDictionary(i=>i,i=>new int[i.original.Length]);
 foreach(var item in items)foreach(var ids in FinalFit.Units(item,parts)){int n=groups.Count;groups.Add((item,ids));foreach(int i in ids)map[item][i]=n;}
 var edges=parts.Select(part=>{var seen=new HashSet<ulong>();var list=new List<(int,int)>();for(int t=0;t<part.tris.Length;t+=3)for(int e=0;e<3;e++){int i=part.tris[t+e],j=part.tris[t+(e+1)%3];ulong k=((ulong)Math.Min(i,j)<<32)|(uint)Math.Max(i,j);if(seen.Add(k))list.Add((i,j));}return list;}).ToArray();
 // Preserve authored sewn/interlocked contacts; solve pairs that were originally separate.
var attached=new bool[parts.Count,parts.Count];
for(int a=0;a<parts.Count;a++)for(int b=a+1;b<parts.Count;b++){
 bool crosses=edges[a].Any(edge=>parts[b].original.IntersectsSegment(parts[a].item.original[edge.Item1],parts[a].item.original[edge.Item2]))||edges[b].Any(edge=>parts[a].original.IntersectsSegment(parts[b].item.original[edge.Item1],parts[b].item.original[edge.Item2]));attached[a,b]=attached[b,a]=crosses;
}
for(int pass=0;pass<=40;pass++){
 if(EditorUtility.DisplayCancelableProgressBar("Add_BreastBig","交差する辺の検証・補正",pass/40f))throw new OperationCanceledException();
 var surfaces=parts.Select(p=>new Surface(p.item.result,p.tris)).ToArray();var bounds=parts.Select(p=>{var b=new Bounds(p.item.result[p.ids[0]],Vector3.zero);foreach(int i in p.ids)b.Encapsulate(p.item.result[i]);return b;}).ToArray();
 var translations=parts.Select(p=>p.item.result[p.ids[0]]-p.item.original[p.ids[0]]).ToArray();var rigid=parts.Select((p,k)=>p.ids.All(i=>((p.item.result[i]-p.item.original[i])-translations[k]).sqrMagnitude<1e-8f)).ToArray();
 var corrections=new Vector3[groups.Count];var counts=new int[groups.Count];int crossings=0,fixes=0;
 for(int a=0;a<parts.Count;a++)for(int b=0;b<parts.Count;b++){
 if(a==b||attached[a,b]||!bounds[a].Intersects(bounds[b]))continue;
 // The relative geometry of a common rigid translation is unchanged (1 micrometre tolerance).
 if(rigid[a]&&rigid[b]&&(translations[a]-translations[b]).sqrMagnitude<1e-8f)continue;var source=parts[a];var target=parts[b];
 foreach(var edge in edges[a]){int i=edge.Item1,j=edge.Item2;var hit=surfaces[b].SegmentHit(source.item.result[i],source.item.result[j]);if(!hit.HasValue||target.original.IntersectsSegment(source.item.original[i],source.item.original[j]))continue;crossings++;
 var h=hit.Value;int t=h.triangle*3;int ta=target.tris[t],tb=target.tris[t+1],tc=target.tris[t+2];var p=target.item.original;var n=Vector3.Cross(p[tb]-p[ta],p[tc]-p[ta]).normalized;
 float di=Vector3.Dot(source.item.original[i]-p[ta],n),dj=Vector3.Dot(source.item.original[j]-p[ta],n);if(di*dj<=0||Mathf.Min(Mathf.Abs(di),Mathf.Abs(dj))<.005f)continue;
 float sign=Mathf.Sign(di);var normal=h.normal*sign;
 foreach(int v in new[]{i,j}){float gap=Vector3.Dot(source.item.result[v]-h.point,normal);if(gap>=.003f)continue;
 var row=new Dictionary<int,float>();Action<int,float> add=(k,value)=>{if(!row.ContainsKey(k))row[k]=0;row[k]+=value;};add(map[source.item][v],1);add(map[target.item][ta],-h.bary.x);add(map[target.item][tb],-h.bary.y);add(map[target.item][tc],-h.bary.z);float norm=row.Sum(k=>k.Value*k.Value);if(norm<.1f)continue;
 float need=Mathf.Min(.03f,.006f-gap);foreach(var kv in row){corrections[kv.Key]+=normal*(need*kv.Value/norm);counts[kv.Key]++;}fixes++;
 }
 }
 }
 log("辺交差補正 "+pass+": 元は離れていた部品間の交差="+crossings+" 補正候補="+fixes);if(fixes==0||pass==40){if(crossings>0)log("追加補正対象: 部品間の交差が "+crossings+" 辺あります。");return crossings;}
 for(int g=0;g<groups.Count;g++)if(counts[g]>0){var d=Vector3.ClampMagnitude(corrections[g]/counts[g],.03f);foreach(int i in groups[g].ids)groups[g].item.result[i]+=d;}
 }
 return 0;
 }
 }
}
