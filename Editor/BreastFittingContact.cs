using System;using System.Collections.Generic;using System.Linq;using UnityEngine;using UnityEditor;
namespace Wakorie.AddBreastBig {
 // Small fittings may need a sub-millimetre placement adjustment after cloth deformation.
 // Accept only moves that reduce actual intersections, without changing fitting geometry.
 internal static class FittingContact {
 internal static void Resolve(List<LayerFit.Item> items,Surface body,float strength,Action<string> log){
 var parts=LayerFit.Parts(items,new Profile());var moved=parts.Select(p=>new Surface(p.item.result,p.tris)).ToArray();
 Func<LayerFit.Part,Bounds> bound=p=>{var b=new Bounds(p.item.result[p.ids[0]],Vector3.zero);foreach(int i in p.ids)b.Encapsulate(p.item.result[i]);return b;};var bounds=parts.Select(bound).ToArray();
 var edges=parts.Select(p=>{var keys=new HashSet<ulong>();var list=new List<(int,int)>();for(int t=0;t<p.tris.Length;t+=3)for(int e=0;e<3;e++){int i=p.tris[t+e],j=p.tris[t+(e+1)%3];ulong key=((ulong)Math.Min(i,j)<<32)|(uint)Math.Max(i,j);if(keys.Add(key))list.Add((i,j));}return list;}).ToArray();
 var authored=new Dictionary<ulong,bool>();
 Func<int,int,int> pair=(a,b)=>{if(!bounds[a].Intersects(bounds[b]))return 0;ulong key=((ulong)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);bool attached;if(!authored.TryGetValue(key,out attached)){attached=edges[a].Any(e=>parts[b].original.IntersectsSegment(parts[a].item.original[e.Item1],parts[a].item.original[e.Item2]))||edges[b].Any(e=>parts[a].original.IntersectsSegment(parts[b].item.original[e.Item1],parts[b].item.original[e.Item2]));authored[key]=attached;}if(attached)return 0;
 return edges[a].Count(e=>moved[b].IntersectsSegment(parts[a].item.result[e.Item1],parts[a].item.result[e.Item2]))+edges[b].Count(e=>moved[a].IntersectsSegment(parts[b].item.result[e.Item1],parts[b].item.result[e.Item2]));};
 Func<int,int> count=a=>Enumerable.Range(0,parts.Count).Where(b=>b!=a).Sum(b=>pair(a,b));
 var bodyMoved=new Surface(body.vertices.Select((p,i)=>p+body.deltas[i]*strength).ToArray(),body.triangles);
 var directions=new List<Vector3>();for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)if(x!=0||y!=0||z!=0)directions.Add(new Vector3(x,y,z).normalized);
 int changed=0;
 for(int pass=0;pass<2;pass++)for(int a=0;a<parts.Count;a++){
 var p=parts[a];var size=p.bounds.size;if(Mathf.Max(size.x,Mathf.Max(size.y,size.z))>1.5f)continue;int initial=count(a);if(initial==0)continue;
 if(EditorUtility.DisplayCancelableProgressBar("Add_BreastBig","小型留め具の接触位置を検証",a/(float)parts.Count))throw new OperationCanceledException();
 var original=p.ids.Select(i=>p.item.result[i]).ToArray();var oldBody=original.Select(v=>bodyMoved.Nearest(v).Signed(v)).ToArray();int best=initial;var shift=Vector3.zero;
 foreach(float radius in new[]{.005f,.01f,.02f,.04f,.08f}){foreach(var dir in directions){var delta=dir*radius;bool safe=true;
 for(int k=0;k<original.Length;k++){var v=original[k]+delta;if(bodyMoved.Nearest(v).Signed(v)<Mathf.Min(-.005f,oldBody[k]-.001f)){safe=false;break;}}
 if(!safe)continue;for(int k=0;k<p.ids.Length;k++)p.item.result[p.ids[k]]=original[k]+delta;moved[a]=new Surface(p.item.result,p.tris);bounds[a]=bound(p);int score=count(a);if(score<best){best=score;shift=delta;}if(best==0)break;
 }if(best==0)break;}
 for(int k=0;k<p.ids.Length;k++)p.item.result[p.ids[k]]=original[k]+shift;moved[a]=new Surface(p.item.result,p.tris);bounds[a]=bound(p);
 if(best<initial){changed++;log(p.item.renderer.name+": 小型留め具の交差 "+initial+" → "+best+" / 移動cm="+shift.magnitude);}
 }
 int remaining=0;for(int a=0;a<parts.Count;a++)for(int b=a+1;b<parts.Count;b++)remaining+=pair(a,b);log("留め具補正後の交差検査: 新規交差辺="+remaining+" / 調整部品="+changed);if(remaining>0)log("要確認: 未解消の部品間交差があります。");
 }
 }
}
