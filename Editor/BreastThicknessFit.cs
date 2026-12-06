using System.Linq;
using System;
using System.Collections.Generic;
using UnityEngine;
namespace Wakorie.AddBreastBig {
 internal static class ThicknessFit {
  static Vector3[] Normals(Vector3[] v,int[] t){var n=new Vector3[v.Length];for(int k=0;k<t.Length;k+=3){int a=t[k],b=t[k+1],c=t[k+2];var face=Vector3.Cross(v[b]-v[a],v[c]-v[a]);n[a]+=face;n[b]+=face;n[c]+=face;}for(int i=0;i<n.Length;i++)n[i]=n[i].normalized;return n;}
  // Pair nearby oppositely facing sheets by geometry, independent of material/object names.
  // Mutual matches avoid linking unrelated neighbouring folds or adjacent garments.
  internal static void Preserve(LayerFit.Item item,Surface body,Action<string> log){
   var p=item.original;var q=item.result;var t=item.renderer.sharedMesh.triangles;var n=Normals(p,t);var moved=Normals(q,t);
   const float radius=.4f;var grid=new Dictionary<Vector3Int,List<int>>();for(int i=0;i<p.Length;i++){var key=Vector3Int.FloorToInt(p[i]/radius);if(!grid.ContainsKey(key))grid[key]=new List<int>();grid[key].Add(i);}
   var match=new int[p.Length];for(int i=0;i<p.Length;i++)match[i]=-1;
   for(int i=0;i<p.Length;i++){var key=Vector3Int.FloorToInt(p[i]/radius);float best=radius*radius;
    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++){List<int> ids;if(!grid.TryGetValue(key+new Vector3Int(x,y,z),out ids))continue;
     foreach(int j in ids){if(i==j||Vector3.Dot(n[i],n[j])>-.65f)continue;var offset=p[j]-p[i];float d=offset.sqrMagnitude;if(d>=best)continue;if(d>1e-10f&&Mathf.Abs(Vector3.Dot(offset.normalized,n[i]))<.72f)continue;best=d;match[i]=j;}
    }
   }

   // Small connected ornaments keep their internal geometry; pair the two sides
   // before grouping so a clasp cannot split into independently moving sheets.
   var parent=new int[p.Length];for(int i=0;i<p.Length;i++)parent[i]=i;
   Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));
   Action<int,int> join=(a,b)=>{a=find(a);b=find(b);if(a!=b)parent[b]=a;};
   for(int k=0;k<t.Length;k+=3){join(t[k],t[k+1]);join(t[k],t[k+2]);}
   var welded=new Dictionary<Vector3Int,int>();for(int i=0;i<p.Length;i++){var key=Vector3Int.RoundToInt(p[i]*10000);int j;if(welded.TryGetValue(key,out j))join(i,j);else welded[key]=i;if(match[i]>=0&&match[match[i]]==i)join(i,match[i]);}
   var components=new Dictionary<int,List<int>>();for(int i=0;i<p.Length;i++){int key=find(i);if(!components.ContainsKey(key))components[key]=new List<int>();components[key].Add(i);}
   var assemblies=CompactFit.Groups(p,components.Values.Select(ids=>ids.ToArray()));foreach(var ids in assemblies)foreach(int i in ids)join(ids[0],i);
   components=new Dictionary<int,List<int>>();for(int i=0;i<p.Length;i++){int key=find(i);if(!components.ContainsKey(key))components[key]=new List<int>();components[key].Add(i);}
   var rigid=new Dictionary<int,Vector3>();foreach(var entry in components){var ids=entry.Value;if(ids.Count<12)continue;var bounds=new Bounds(p[ids[0]],Vector3.zero);var displacement=Vector3.zero;foreach(int i in ids){bounds.Encapsulate(p[i]);displacement+=q[i]-p[i];}var size=bounds.size;
    if(Mathf.Max(size.x,Mathf.Max(size.y,size.z))<=5f)rigid[entry.Key]=displacement/ids.Count;
   }

   int paired=0,inverted=0;float worstBefore=0,worstAfter=0;
   for(int i=0;i<p.Length;i++){int j=match[i];if(j<=i||match[j]!=i)continue;if((q[i]-p[i]).sqrMagnitude+(q[j]-p[j]).sqrMagnitude<1e-10f)continue;
    int outer=body.Nearest(p[i]).Signed(p[i])>=body.Nearest(p[j]).Signed(p[j])?i:j;int inner=outer==i?j:i;
    var rest=p[inner]-p[outer];var rotation=moved[outer].sqrMagnitude>.5f?Quaternion.FromToRotation(n[outer],moved[outer]):Quaternion.identity;var desired=rotation*rest;
    float length=rest.magnitude;float before=(q[inner]-q[outer]).magnitude;worstBefore=Mathf.Max(worstBefore,Mathf.Abs(before-length));
    if(length>.0001f&&Vector3.Dot(q[inner]-q[outer],desired)<=0)inverted++;
    // Keep the sheet already furthest outward; never pull a collision-corrected
    // inner sheet back through the body while reconstructing the rest thickness.
    var outerCandidate=q[inner]-desired;var outward=body.Nearest(p[outer]).normal;
    if(Vector3.Dot(outerCandidate-q[outer],outward)>0)q[outer]=outerCandidate;
    q[inner]=q[outer]+desired;worstAfter=Mathf.Max(worstAfter,Mathf.Abs((q[inner]-q[outer]).magnitude-length));paired++;
   }

   // Back-sheet vertices without a reciprocal vertex match still follow an
   // opposing outer triangle. Barycentric transfer supports unequal tessellation.
   var outerTris=new List<int>();for(int k=0;k<t.Length;k+=3){int a=t[k],b=t[k+1],c=t[k+2];var center=(p[a]+p[b]+p[c])/3;var normal=Vector3.Cross(p[b]-p[a],p[c]-p[a]).normalized;if(Vector3.Dot(normal,body.Nearest(center).normal)<-.25f){outerTris.Add(a);outerTris.Add(b);outerTris.Add(c);}}
   int projected=0;
   if(outerTris.Count>0){var delta=new Vector3[p.Length];for(int i=0;i<p.Length;i++)delta[i]=q[i]-p[i];var sheet=new Surface(p,outerTris.ToArray(),delta);
    for(int i=0;i<p.Length;i++){if(delta[i].sqrMagnitude<1e-10f||Vector3.Dot(n[i],body.Nearest(p[i]).normal)<.25f)continue;var hit=sheet.Nearest(p[i]);if(hit.distance>.4f||Vector3.Dot(n[i],hit.normal)>-.5f)continue;
     var offset=p[i]-hit.point;if(offset.sqrMagnitude>1e-10f&&Mathf.Abs(Vector3.Dot(offset.normalized,hit.normal))<.65f)continue;
     q[i]=p[i]+sheet.Fitted(p[i],1);projected++;
    }
   }
   foreach(var entry in rigid)foreach(int i in components[entry.Key])q[i]=p[i]+entry.Value;
   log(item.renderer.name+": 小型部品の形状保持="+rigid.Count);
   log(item.renderer.name+": 裏面の三角形追従="+projected);

   log(item.renderer.name+": 厚みペア="+paired+" / 補正前反転="+inverted+" / ペア補正段階の最大厚み誤差cm="+worstBefore+" → "+worstAfter);
  }
 }
}