// Transliterated from public/_liveries.js SKILL_FINISH_GLSL; no JS in player.
float sourceMod(float x, float y) { return x-y*floor(x/y); }
float ink(float distance, float width) {
  return 1.0 - smoothstep(width, width + .009, distance);
}
float stroke(float2 p, float2 a, float2 b, float width) {
  float2 d = b - a;
  return ink(length(p - a - d * clamp(dot(p-a,d)/dot(d,d),0.,1.)), width);
}
float gate(float2 p, float2 center) {
  float2 d = abs(p-center);
  return ink(abs(max(d.x,d.y)-.086),.019);
}
float3 circuit(float2 p) {
  float3 c = lerp(float3(.08,.12,.15), float3(.12,.22,.21),step(.33,abs(p.x)));
  float2 a=float2(-.12,-.54), b=float2(.19,-.10), d=float2(-.15,.48);
  float2 j=float2(a.x,-.36), k=float2(b.x,-.05), m=float2(d.x,.30);
  float path=max(max(stroke(p,a,j,.035),stroke(p,j,b,.035)),
                 max(stroke(p,b,k,.035),max(stroke(p,k,m,.035),stroke(p,m,d,.035))));
  c=lerp(c,float3(.28,.89,.83),path);
  // Three solder pads interrupt a continuous etched trace.
  for(int i=0;i<3;i++) {
    float2 center = i==0?a:(i==1?b:d);
    float2 delta=abs(p-center);
    c=lerp(c,float3(.07,.11,.19),ink(max(delta.x,delta.y),.083));
    c=lerp(c,i==2?float3(.98,.65,.36):float3(.80,1.,.49),gate(p,center));
    c=lerp(c,float3(.97,.83,.54),ink(max(delta.x,delta.y),.034));
  }
  return c;
}
float fish(float2 p) {
  float body=ink(abs(p.x)/.075 + abs(p.y)/.15,1.);
  float tail=step(.105,p.y)*step(p.y,.208)*step(abs(p.x),.85*(p.y-.097));
  return max(body,tail);
}
float3 skimmer(float3 p,float3 n) {
  float x=abs(p.x), z=p.z;
  float3 c=lerp(float3(.13,.38,.43),float3(.28,.66,.62),clamp(.38+.36*p.y+.20*z,0.,1.));
  float ribbon=.13+.25*x;
  c=lerp(c,float3(.85,.80,.93),ink(abs(z-ribbon),.137));
  float shoal=0.;
  for(int i=0;i<3;i++){
    float t=.17+float(i)*.31;
    shoal=max(shoal,fish(float2(z-ribbon,(x-t)*1.38)));
  }
  c=lerp(c,float3(.17,.12,.27),shoal);
  float belly=max(step(n.y,-.5),(1.-step(.5,n.y))*(1.-smoothstep(-.36,-.17,p.y)));
  return lerp(c,float3(.99,.91,.81),belly);
}
float3 intercept(float2 p) {
  float sweep=p.y-1.32*abs(p.x);
  float3 c=lerp(float3(.16,.24,.54),float3(.10,.14,.29),step(.34,p.y));
  c=lerp(c,float3(.94,.95,.87),ink(abs(sweep+.62),.105));
  c=lerp(c,float3(.40,.75,1.),ink(abs(sweep+.31),.047));
  if(p.y<-.79) c=float3(1.,.32,.17);
  return c;
}
float3 mineral(float2 p) {
  // A displaced mineral bed crosses the whole beam. A bright narrow vein follows its footwall.
  float h=p.y+.44*p.x+.14*abs(p.x+.28)-.10*abs(p.x-.36)+.16*step(.12,p.x);
  float3 c=float3(.17,.16,.21);
  if(h>-.58) c=float3(.49,.28,.29);
  if(h>-.34) c=float3(.84,.53,.31);
  if(h>-.15) c=float3(.24,.42,.40);
  if(h>.09) c=float3(.35,.76,.68);
  if(h>.22) c=float3(.15,.25,.30);
  if(h>.53) c=float3(.21,.19,.25);
  return lerp(c,float3(.89,.95,.73),ink(abs(h-.205),.024));
}
float3 joinery(float2 p) {
  // Alternating plate fingers make the joint readable on the narrowest spine.
  float split=sourceMod(floor((p.y+.95)/.32),2.)<.5?-.15:.15;
  float cell=frac((p.y+.95)/.32);
  float edge=abs(p.x-split);
  if(abs(p.x)<.15) edge=min(edge,min(cell,1.-cell)*.32);
  float3 c=p.x<split?float3(.87,.85,.72):float3(.65,.29,.16);
  c=lerp(c,float3(.19,.15,.16),ink(edge,.022));
  c=lerp(c,float3(1.,.69,.32),ink(abs(p.x-split-.045),.014)*step(.15,cell)*step(cell,.81));
  return c;
}
float3 salvage(float2 p) {
  float3 c=float3(.28,.15,.29);
  float strap=abs(abs(p.x)-(.13+.35*(p.y+.56)));
  c=lerp(c,float3(.96,.62,.15),ink(strap,.097));
  c=lerp(c,float3(.34,.16,.18),ink(strap,.012));
  // The squared clasp closes the two recovery straps toward the bow.
  float2 q=abs(p-float2(0.,-.38));
  float clasp=max(q.x/.24,q.y/.146);
  c=lerp(c,float3(.15,.17,.21),ink(clasp,1.));
  c=lerp(c,float3(.90,.88,.72),ink(abs(clasp-.85),.13));
  return c;
}
float3 waybill(float2 p) {
  float3 c=lerp(float3(.67,.17,.12),float3(.84,.28,.16),step(.39,abs(p.x)));
  float label=ink(abs(p.y-.04),.33);
  c=lerp(c,float3(.95,.87,.65),label);
  float bars=max(ink(abs(p.x+.29),.041),ink(abs(p.x+.14),.019));
  bars=max(bars,max(ink(abs(p.x+.025),.036),ink(abs(p.x-.13),.015)));
  bars=max(bars,max(ink(abs(p.x-.24),.030),ink(abs(p.x-.37),.018)));
  c=lerp(c,float3(.17,.13,.14),bars*ink(abs(p.y-.04),.22));
  return c;
}
