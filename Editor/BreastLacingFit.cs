using System;using System.Linq;using System.Collections.Generic;using UnityEngine;
namespace Wakorie.AddBreastBig {
 internal static class LacingFit {
  static Vector3 Axis(Vector3[] points,Vector3 center,Vector3 seed){var axis=seed.normalized;for(int pass=0;pass<16;pass++){var next=Vector3.zero;foreach(var p in points){var v=p-center;next+=v*Vector3.Dot(v,axis);}if(next.sqrMagnitude<1e-12f)break;axis=next.normalized;}return axis;}
  internal static void Resolve(List<LayerFit.Item> items,Profile profile,Action<string> log){
   var parts=LayerFit.Parts(items,profile);var fields=parts.Select(part=>new Surface(part.item.original,part.tris,part.item.result.Select((v,i)=>v-part.item.original[i]).ToArray())).ToArray();int count=0;
   foreach(var part in parts){var p=part.item.original;var q=part.item.result;var center=part.ids.Aggregate(Vector3.zero,(s,i)=>s+p[i])/part.ids.Length;var size=part.bounds.size;
    var seed=size.x>=size.y&&size.x>=size.z?Vector3.right:size.y>=size.z?Vector3.up:Vector3.forward;
    var points=part.ids.Select(i=>p[i]).ToArray();var axis=Axis(points,center,seed);float min=points.Min(v=>Vector3.Dot(v-center,axis)),max=points.Max(v=>Vector3.Dot(v-center,axis));float length=max-min;
    var side=Vector3.Cross(axis,Mathf.Abs(axis.z)<.8f?Vector3.forward:Vector3.up).normalized;var up=Vector3.Cross(axis,side);
    float width=points.Max(v=>Vector3.Dot(v-center,side))-points.Min(v=>Vector3.Dot(v-center,side));float depth=points.Max(v=>Vector3.Dot(v-center,up))-points.Min(v=>Vector3.Dot(v-center,up));
    // A long, narrow, nearly straight band. Excludes bows, garment panels and long hanging straps.
    float across=Mathf.Sqrt(width*width+depth*depth);
    if(length<2||length>14||across>1.2f||length<3.5f*across||Mathf.Abs(axis.z)>.85f)continue;
    var ends=new[]{part.ids.Where(i=>Vector3.Dot(p[i]-center,axis)<min+length*.12f).ToArray(),part.ids.Where(i=>Vector3.Dot(p[i]-center,axis)>max-length*.12f).ToArray()};
    var delta=new Vector3[2];int anchored=0;
    for(int end=0;end<2;end++){var ids=ends[end];if(ids.Length==0)continue;var at=ids.Aggregate(Vector3.zero,(s,i)=>s+p[i])/ids.Length;delta[end]=ids.Aggregate(Vector3.zero,(s,i)=>s+q[i]-p[i])/ids.Length;
     float best=.6f;for(int j=0;j<parts.Count;j++){var support=parts[j];if(support==part||support.bounds.size.magnitude>6||support.bounds.size.magnitude<.25f)continue;var hit=fields[j].Nearest(at);if(hit.distance>=best)continue;best=hit.distance;delta[end]=fields[j].Fitted(at,1);}if(best<.6f)anchored++;
    }
    // Require both ends near attachment geometry: a free decorative ribbon is not a lace span.
    if(anchored<2){log(part.item.renderer.name+": 帯候補 L="+length+" W="+across+" 固定端="+anchored);continue;}
    if(delta[0].sqrMagnitude+delta[1].sqrMagnitude<1e-8f)continue;
    foreach(int i in part.ids){float along=Vector3.Dot(p[i]-center,axis);float s=Mathf.Clamp01((along-min)/length);float blend=s*s*(3-2*s);var tangent=axis+(delta[1]-delta[0])*(6*s*(1-s)/length);var rotation=Quaternion.FromToRotation(axis,tangent.normalized);var offset=p[i]-center-axis*along;q[i]=p[i]+Vector3.Lerp(delta[0],delta[1],blend)+rotation*offset-offset;}

    count++;log(part.item.renderer.name+": 編み上げ帯を固定端間で再構成 L="+length+" W="+across);
   }
   log("編み上げ帯の補正="+count);
  }
 }
}