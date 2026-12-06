using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal sealed class Surface
    {
        internal readonly Vector3[] vertices, deltas;
        internal readonly int[] triangles;
        readonly int[] order;
        readonly List<Node> nodes = new List<Node>();
        struct Node { public Bounds bounds; public int start, count, left, right; }
        internal struct Hit
        {
            public Vector3 point, normal, bary, delta;
            public float distance;
            public int triangle;
            public float Signed(Vector3 p) => Vector3.Dot(p-point, normal) >= 0 ? distance : -distance;
        }
        internal Surface(Vector3[] v, int[] t, Vector3[] d = null)
        {
            vertices=v;triangles=t;deltas=d;order=new int[t.Length/3];
            if(order.Length==0) throw new InvalidOperationException("参照メッシュに面がありません。");
            for(int i=0;i<order.Length;i++) order[i]=i;
            Build(0,order.Length);
        }
        Vector3 Center(int i) => (vertices[triangles[i*3]]+vertices[triangles[i*3+1]]+vertices[triangles[i*3+2]])/3;
        int Build(int start,int count)
        {
            int id=nodes.Count;nodes.Add(default);
            Bounds b=new Bounds(vertices[triangles[order[start]*3]],Vector3.zero);
            for(int i=start;i<start+count;i++) for(int k=0;k<3;k++) b.Encapsulate(vertices[triangles[order[i]*3+k]]);
            Node n=new Node{bounds=b,start=start,count=count,left=-1,right=-1};
            if(count>8)
            {
                int axis=b.size.x>b.size.y ? 0:1;if(b.size.z>b.size[axis]) axis=2;
                Array.Sort(order,start,count,Comparer<int>.Create((a,c)=>Center(a)[axis].CompareTo(Center(c)[axis])));
                n.left=Build(start,count/2);n.right=Build(start+count/2,count-count/2);
            }
            nodes[id]=n;return id;
        }
        internal Hit Nearest(Vector3 p)
        {
            Hit h=new Hit{distance=float.PositiveInfinity,triangle=-1};Find(0,p,ref h);return h;
        }
        void Find(int id,Vector3 p,ref Hit h)
        {
            Node n=nodes[id];if(n.bounds.SqrDistance(p)>h.distance*h.distance) return;
            if(n.left>=0)
            {
                int a=n.left,b=n.right;
                if(nodes[a].bounds.SqrDistance(p)>nodes[b].bounds.SqrDistance(p)){a=n.right;b=n.left;}
                Find(a,p,ref h);Find(b,p,ref h);return;
            }
            for(int j=n.start;j<n.start+n.count;j++)
            {
                int t=order[j],a=triangles[t*3],b=triangles[t*3+1],c=triangles[t*3+2];
                Vector3 bary=Closest(p,vertices[a],vertices[b],vertices[c]);
                Vector3 q=vertices[a]*bary.x+vertices[b]*bary.y+vertices[c]*bary.z;
                float dist=(q-p).magnitude;
                if(dist>=h.distance) continue;
                h=new Hit{point=q,bary=bary,distance=dist,triangle=t,normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).normalized,
                    delta=deltas==null?Vector3.zero:deltas[a]*bary.x+deltas[b]*bary.y+deltas[c]*bary.z};
            }
        }
        internal Vector3 Fitted(Vector3 p,float amount)
        {
            Hit h=Nearest(p);int a=triangles[h.triangle*3],b=triangles[h.triangle*3+1],c=triangles[h.triangle*3+2];
            Vector3 n=Vector3.Cross(vertices[b]+deltas[b]-vertices[a]-deltas[a],vertices[c]+deltas[c]-vertices[a]-deltas[a]);
            Vector3 offset=p-h.point;
            return (h.delta+(n.sqrMagnitude>1e-12f?Quaternion.FromToRotation(h.normal,n.normalized)*offset-offset:Vector3.zero))*Deformer.Smooth(0,.24f,amount);
        }
        internal Hit? SegmentHit(Vector3 a,Vector3 b)
        {
            var delta=b-a;float length=delta.magnitude;if(length<.002f)return null;
            var direction=delta/length;var ray=new Ray(a+direction*.001f,direction);float distance=length-.002f;bool hit=false;RayFind(0,ray,ref distance,ref hit);return hit ? (Hit?)Nearest(ray.GetPoint(distance)):null;
        }
        internal bool IntersectsSegment(Vector3 a,Vector3 b){var delta=b-a;float length=delta.magnitude;if(length<.002f)return false;var direction=delta/length;var ray=new Ray(a+direction*.001f,direction);float distance=length-.002f;bool hit=false;RayFind(0,ray,ref distance,ref hit);return hit;}
        internal Vector3? Front(float z)=>Front(0,z);
        internal Vector3? Front(float x,float z)
        {
            Ray ray=new Ray(new Vector3(x,-200,z),Vector3.up);float best=400;bool hit=false;RayFind(0,ray,ref best,ref hit);
            return hit ? (Vector3?)ray.GetPoint(best):null;
        }
        void RayFind(int id,Ray ray,ref float best,ref bool hit)
        {
            Node n=nodes[id];float near;if(!n.bounds.IntersectRay(ray,out near)||near>best)return;
            if(n.left>=0){RayFind(n.left,ray,ref best,ref hit);RayFind(n.right,ray,ref best,ref hit);return;}
            for(int j=n.start;j<n.start+n.count;j++)
            {
                int t=order[j]*3;Vector3 a=vertices[triangles[t]],e1=vertices[triangles[t+1]]-a,e2=vertices[triangles[t+2]]-a;
                Vector3 p=Vector3.Cross(ray.direction,e2);float det=Vector3.Dot(e1,p);if(Mathf.Abs(det)<1e-8f)continue;
                Vector3 s=ray.origin-a;float u=Vector3.Dot(s,p)/det;if(u<0||u>1)continue;
                Vector3 q=Vector3.Cross(s,e1);float v=Vector3.Dot(ray.direction,q)/det;if(v<0||u+v>1)continue;
                float d=Vector3.Dot(e2,q)/det;if(d>=0&&d<best){best=d;hit=true;}
            }
        }
        static Vector3 Closest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            Vector3 ab=b-a,ac=c-a,ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
            if(d1<=0&&d2<=0)return new Vector3(1,0,0);
            Vector3 bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
            if(d3>=0&&d4<=d3)return new Vector3(0,1,0);
            float vc=d1*d4-d3*d2;
            if(vc<=0&&d1>=0&&d3<=0){float v=d1/(d1-d3);return new Vector3(1-v,v,0);}
            Vector3 cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
            if(d6>=0&&d5<=d6)return new Vector3(0,0,1);
            float vb=d5*d2-d1*d6;
            if(vb<=0&&d2>=0&&d6<=0){float w=d2/(d2-d6);return new Vector3(1-w,0,w);}
            float va=d3*d6-d5*d4;
            if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0){float w=(d4-d3)/((d4-d3)+(d5-d6));return new Vector3(0,1-w,w);}
            float sum=va+vb+vc;if(Mathf.Abs(sum)<1e-20f)return new Vector3(1,0,0);
            return new Vector3(va,vb,vc)/sum;
        }
    }
}
