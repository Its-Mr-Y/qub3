using System;
using System.IO;
using Qub3.UnityClient;
using UnityEngine;

static class Program
{
    static void Check(bool yes, string message) { if(!yes)throw new Exception(message); }
    static void Near(double actual,double expected,string where) => Check(Math.Abs(actual-expected)<0.00003, $"{where}: {actual} != {expected}");
    static void Main(string[] args)
    {
        var source = File.ReadAllText(args[0]);
        var renderer = File.ReadAllText(args[1]);
        var shader = File.ReadAllText(args[2]);
        var host = File.ReadAllText(args[3]);
        Check(source.Contains("const n = 32") && source.Contains("shape === 'stitch' ? 2 : 3") &&
            source.Contains("phase = u * 13 - t * 3") && source.Contains("opacity: shape === 'stitch' ? 0.87 : 0.56") &&
            source.Contains("indices.push(a, a + 1, a + 2, a + 1, a + 3, a + 2)"), "Source oracle shifted");
        Check(renderer.Contains("Graphics.DrawMeshInstanced") && renderer.Contains("DrawRibbons(slot, shape == \"stitch\"") &&
            renderer.Contains("slot >= MaxSlots") && renderer.Contains("ribbonSlots[i].Meshes") &&
            renderer.Contains("Matrix4x4.TRS(socket, rotation, Vector3.one * hullSize)") &&
            renderer.Contains("pool.Meshes[lane].RecalculateBounds()"), "Particle/transform/bound/disposal wiring changed");
        Check(host.Contains("bool spriteOn = emission && throttle.HasValue") && host.Contains("if (!spriteOn) return;") &&
            host.Contains("plume?.Draw(slot.Index, slot.TrailId") && host.Contains("const int Capacity = 64") &&
            host.Contains("slot.Sprite.SetActive(false)"), "Visible/known-throttle/bounded host gate changed");
        Check(renderer.Contains("pool.Meshes[lane].SetVertices(pool.Positions[lane]") &&
            renderer.Contains("pool.Meshes[lane].colors = pool.Colors[lane]") &&
            renderer.Contains("OwnedUnityResources.Release(ribbonMaterial)"), "Pooled buffers or resource cleanup changed");
        Check(shader.Contains("Blend One One") && shader.Contains("Cull Off") && shader.Contains("ZWrite Off") &&
            shader.Contains("v.color * _Tint"), "Ribbon double-side additive color shader changed");
        Check(ShipAchievementRibbon.Vertices==66 && ShipAchievementRibbon.Segments==32 &&
            ShipAchievementRibbon.Lanes(true)==2 && ShipAchievementRibbon.Lanes(false)==3, "Strip capacity");
        var verts=new Vector3[66]; var cols=new Color[66];
        Color core=new Color(.88f,.67f,.13f), edge=new Color(.11f,.2f,.91f);
        foreach (bool stitch in new[]{true,false})
        foreach(int lane in new[]{0,1,2})
        {
            if(stitch && lane==2)continue;
            foreach(double t in new[]{0, .72, 7.5})
            foreach(double power in new[]{.62,1.8})
            {
                ShipAchievementRibbon.Fill(stitch,lane,t,power,verts);
                ShipAchievementRibbon.FillColors(stitch,lane,core,edge,cols);
                for(int i=0;i<=32;i+=8)
                {
                    // Independent direct JS-expression oracle from public/_partB.js:589-608.
                    double u=i/32d, w0=.73*Math.Sqrt(power), length=5.4*power;
                    double x=stitch?(lane==0?-1:1)*Math.Sin(u*13-t*3)*w0*(.25+u):
                        Math.Sin(u*10-t*2+lane*.55)*w0*(.25+u);
                    double y=stitch?(lane==0?-1:1)*Math.Cos(u*13-t*3)*w0*.11:
                        (lane-1)*w0*(.12+u*.4);
                    double width=w0*(stitch?.1:.27)*(1-.7*u);
                    Near(verts[2*i].x,x,"left x"); Near(verts[2*i].y,y-width,"left y");
                    Near(verts[2*i].z,-length*u,"mirrored exhaust");
                    Near(verts[2*i+1].x,x+.5*width,"right twist x");
                    Near(verts[2*i+1].y,y+width,"right y"); Near(verts[2*i+1].z,-length*u,"right z");
                    double blend=stitch?Math.Min(1,u*8):(lane+u)/(stitch?2d:3d);
                    double fade=(1-u)*(stitch?.87:.56);
                    Near(cols[2*i].r,(core.r+(edge.r-core.r)*blend)*fade,"source core->edge, opacity");
                    Near(cols[2*i].g,(core.g+(edge.g-core.g)*blend)*fade,"green");
                    Near(cols[2*i+1].b,(core.b+(edge.b-core.b)*blend)*fade,"edge");
                    Near(cols[2*i].a,fade,"opacity");
                    Near(cols[2*i+1].r,cols[2*i].r,"double sided color");
                }
            }
        }
        foreach(var fail in new Action[]{()=>ShipAchievementRibbon.Fill(true,2,0,1,verts),
            ()=>ShipAchievementRibbon.FillColors(false,3,core,edge,cols),
            ()=>ShipAchievementRibbon.Fill(false,0,0,1,new Vector3[1])})
        { bool rejected=false; try { fail(); } catch(ArgumentException){rejected=true;} Check(rejected,"Bounded input rejected"); }
        Console.WriteLine("PASS ribbon formula 2+3 lanes x 3 times x 2 powers; source/host/shader guards; invalid lane/buffer rejects");
    }
}
