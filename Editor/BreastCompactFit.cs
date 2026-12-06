using System;using System.Collections.Generic;using System.Linq;using UnityEngine;
namespace Wakorie.AddBreastBig {
 // Nearby compact components form a fitting assembly even when their meshes are disconnected.
 internal static class CompactFit {
 internal static List<int[]> Groups(Vector3[] p,IEnumerable<int[]> components){
 var groups=components.Where(ids=>ids.Length>=12).ToArray();var bounds=groups.Select(ids=>{var b=new Bounds(p[ids[0]],Vector3.zero);foreach(int i in ids)b.Encapsulate(p[i]);return b;}).ToArray();
 Func<Bounds,float> extent=b=>Mathf.Max(b.size.x,Mathf.Max(b.size.y,b.size.z));
 var parent=Enumerable.Range(0,groups.Length).ToArray();Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));
 const float reach=.06f;var grid=new Dictionary<Vector3Int,List<(int group,int vertex)>>();
 for(int g=0;g<groups.Length;g++){
 if(extent(bounds[g])>4.5f)continue;
 foreach(int i in groups[g]){var key=Vector3Int.FloorToInt(p[i]/reach);
 for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++){
 List<(int group,int vertex)> near;if(!grid.TryGetValue(key+new Vector3Int(x,y,z),out near))continue;
 foreach(var other in near){int a=find(g),b=find(other.group);if(a==b||(p[i]-p[other.vertex]).sqrMagnitude>reach*reach)continue;var combined=bounds[a];combined.Encapsulate(bounds[b].min);combined.Encapsulate(bounds[b].max);if(extent(combined)>5f)continue;parent[b]=a;bounds[a]=combined;}
 }
 if(!grid.ContainsKey(key))grid[key]=new List<(int group,int vertex)>();grid[key].Add((g,i));
 }
 }
 return Enumerable.Range(0,groups.Length).GroupBy(find).Where(g=>extent(bounds[g.Key])<=5f&&g.All(i=>groups[i].Length>=12)).Select(g=>g.SelectMany(i=>groups[i]).Distinct().ToArray()).ToList();
 }
 }
}
