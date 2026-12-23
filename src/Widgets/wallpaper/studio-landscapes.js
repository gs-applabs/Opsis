// Additional animated wallpapers. The shared optics and terrain functions keep their fragment shaders small.
(function (root) {
    const optics = `
float disc(vec2 d,float r){return 1.-smoothstep(r-.0015,r+.0015,length(d));}
float strands(vec2 p,float f){return abs(sin(p.x*f+2.1*sin(p.y*f*.71)));}
float bank(vec2 p,float t,float seed){
 vec2 q=p*vec2(3.0,13.)+vec2(-t*.032,seed);
 float core=fb(q*.45+vec2(seed,3.));
 float curl=noise(q*.67+vec2(9.7,core));
 return smoothstep(.34,.71,fb(q+vec2(core*1.9,curl*1.15))+noise(q*2.7)*.034);
}
vec3 skyLight(vec2 p,float t,vec2 sun,vec3 low,vec3 high){
 vec3 c=ramp(low,high,smoothstep(-.13,.50,p.y));
 float r=length(p-sun);
 float halo=band(r,.16);
 c+=vec3(.64,.30,.13)*halo*.48;
 float s=disc(p-sun,.038);
 c=mix(c,vec3(1.,.92,.71),s);
 float cloud=bank(p,t,4.7)*band(p.y-.14,.18);
 float cloudShadow=bank(p+vec2(.02,.023),t,4.7);
 return mix(c,vec3(.18,.22,.32)+vec3(.74,.48,.31)*(.31+halo*.6)*(1.-cloudShadow*.78),cloud*.79);
}
vec3 lunar(vec2 d,float r,float phase){
 vec2 q=d/r;
 float rr=length(q);
 float maria=smoothstep(.38,.73,fb(q*2.5+vec2(7.,3.)));
 float mountain=fb(q*14.+9.);
 float limb=sqrt(max(0.,1.-rr*rr));
 float terminator=smoothstep(-.15,.12, q.x+phase*limb);
 float crater=band(length(q-vec2(-.31,-.26))-.115,.022)+band(length(q-vec2(.31,.43))-.15,.021);
 float albedo=.62+.42*mountain-.40*maria+.13*crater;
 return vec3(.97,.93,.86)*albedo*(.69+.31*limb)*terminator + vec3(.09,.12,.19)*(1.-terminator)*limb;
}
float dryRidge(float x,float seed){
 return .52*fb(vec2(x,seed))+.3*(1.-abs(2.*fb(vec2(x*1.8+9.,seed*1.51))-1.))+.18*noise(vec2(x*4.,seed+7.));
}
float spruce(vec2 q,float h,float seed){
 float v=q.y/h;
 float trunk=step(abs(q.x+.007*v),h*.055)*step(-.06,v)*step(v,1.);
 float skirt=abs(q.x+.025*sin(v*3.+seed)*h);
 float layer=fract(v*5.7+seed*.23), margin=h*(1.-v)*(.24+.30*pow(1.-layer,1.7));
 return max(trunk,step(skirt,margin)*step(.05,v)*step(v,1.)*smoothstep(.18,.51,noise(vec2(q.y*270.,q.x*130.+seed))));
}
vec3 waterBands(vec2 p,float y,float t,vec2 light,vec3 base,vec3 tint){
 float z=.42/(.055-y);
 vec2 q=vec2(p.x*z,z);
 float ripple=sin(q.y*20.-t*1.17+sin(q.x*6.+t*.46)+fb(q*3.)*4.);
 float fine=sin(q.y*48.+q.x*7.-t*1.81);
 float sparkle=pow(max(0.,ripple*.72+fine*.28),10.);
 float track=band(p.x-light.x+sin(q.y*4.+t)*.025,.038-y*.32);
 return base+tint*(.13+fb(q*1.2)*.43)+tint*.37*ripple+vec3(1.,.72,.45)*sparkle*track*.70;
}
float finFish(vec2 d,float t){
 vec2 q=d/vec2(.029,.008);
 float spine=sin(q.x*2.3+t)*.15-.09*q.x;
 float body=1.-smoothstep(.96,1.07,length(vec2(q.x,(q.y-spine)*(1.12-.32*q.x))));
 float tailX=-q.x-.83, fork=abs(q.y-spine-sin(t)*.26);
 float tail=step(0.,tailX)*step(tailX,.72)
   * (1.-smoothstep(.022,.10,max(fork-tailX*1.13,tailX*.93-.30-fork)));
 float dorsal=step(.31,q.y)*(1.-smoothstep(.94,1.02,q.y+1.66*abs(q.x+.03)));
 float ventral=step(q.y,-.34)*(1.-smoothstep(.79,.94,-q.y+2.7*abs(q.x-.29)));
 return max(body,max(tail,max(dorsal,ventral)));
}

/* Native-resolution original terrain, conifer and precipitation primitives.
   All remaster animation uses integer harmonics of a 30-second phase. */
float remasterTree(vec2 q,float h,float seed,float wind,float snow){
 float v=q.y/h;
 float bend=wind*v*v*.14*h;
 float x=abs(q.x-bend);
 float trunk=(1.-smoothstep(h*.022,h*.043,x))*step(-.05,v)*step(v,1.);
 float levels=v*(8.+floor(seed*3.));
 float tooth=fract(levels);
 float span=h*(1.-v)*(.18+.43*pow(1.-tooth,1.35));
 float needles=noise(vec2(q.x*890.,q.y*760.+seed*21.));
 float edge=span*(.88+.20*needles);
 float crown=(1.-smoothstep(edge-.002,edge+.0015,x))*step(.08,v)*step(v,1.);
 float cap=smoothstep(.57,.90,tooth)*crown*snow;
 return max(trunk,crown)*(1.+cap);
}
float remasterSnow(vec2 p,float a,float density,float speed,float seed){
 vec2 q=p*density+vec2(sin(a)*.70+sin(2.*a)*.21,a/(2.*PI)*speed);
 vec2 id=floor(q),f=fract(q)-.5;
 float h=hash(vec2(id.x,mod(id.y,speed))+seed);
 vec2 off=vec2(hash(vec2(id.x,mod(id.y,speed))+seed+3.),hash(vec2(id.x,mod(id.y,speed))+seed+7.))*.66-.33;
 float radius=.022+.068*h*h;
 return (1.-smoothstep(radius,radius+.025,length(f-off)))*smoothstep(.42,.93,h);
}

float soaring(vec2 d,float phase){
 float x=abs(d.x)/.030;
 float beat=sin(phase+(d.x<0.?-.17:.17));
 float wing=.006*sin(x*2.77)+.011*beat*x-.003*x*x;
 float width=(.0026-.0014*x)*(.83+.17*cos(phase));
 float feathers=(.00062+.00026*cos(x*44.))*smoothstep(.55,.96,x);
 float flight=(1.-smoothstep(width,width+.0015,abs(d.y-wing+.0014*x)-feathers))
   *(1.-smoothstep(.89,1.04,x));
 float body=(1.-smoothstep(.78,1.14,length(vec2(d.x/.0031,(d.y+.0009)/.0051))));
 float tail=(1.-smoothstep(.0010,.0035,abs(d.x)))
   *smoothstep(-.0088,-.0058,d.y)*(1.-smoothstep(-.0047,-.0024,d.y));
 return max(flight,max(body,tail));
}
`;

    const scenes = {
        'Studio Alpine': `
vec3 scene(vec2 p,vec2 u,float t){
 vec3 c=skyLight(p,t,vec2(-.47,.29),vec3(.76,.71,.58),vec3(.18,.41,.63));
 float shore=.24;
 if(u.y<shore){
  c=waterBands(p,u.y-shore,t,vec2(-.47,.29),vec3(.037,.12,.15),vec3(.13,.36,.37));
 }
 for(int i=0;i<4;i++){
  float k=float(i),x=p.x+k*.065;
  float y=shore+.09-k*.037+dryRidge(x*(2.1+k*.66)+k*5.,24.+k)*(.43-k*.064);
  float yy=u.y<shore? 2.*shore-u.y:u.y;
  if(u.y<shore) x+=sin(u.y*150.+t*1.8)*.012;
  float grain=fb(vec2(x*34.,yy*81.));
  float snow=smoothstep(.11,.23, yy-shore-.094+grain*.12-k*.036);
  vec3 rock=ramp(vec3(.32,.42,.48),vec3(.095,.17,.21),k*.3)*(.58+.82*grain);
  vec3 crust=mix(rock,vec3(.82,.87,.89),snow*.8);
  float opaque=(1.-smoothstep(y-.002,y+.002,yy))*(u.y<shore?.63:1.);
  c=mix(c,crust,opaque);
 }
 for(int i=0;i<3;i++){float k=float(i);c=mix(c,vec3(.08,.11,.15),soaring(p-vec2(fract(.2+k*.11+t*.025)-.5,.20+.021*k),t*2.3+k));}
 return c;
}`,
        'Studio Cedar': `
vec3 scene(vec2 p,vec2 u,float t){
 vec3 c=skyLight(p,t,vec2(.30,.27),vec3(.86,.64,.44),vec3(.16,.40,.45));
 for(int i=0;i<6;i++){
  float k=float(i),z=10.+k*2.3,x=p.x+k*.74;
  float y=.45-k*.067+dryRidge(x*3.,4.+k)*.15;
  float id=floor(x*z), seed=hash(vec2(id,k));
  float offset=fract(x*z)-.5;
  float tree=spruce(vec2(offset/z,u.y-y),.055+seed*.16+k*.009,seed);
  vec3 leaf=ramp(vec3(.26,.41,.38),vec3(.027,.11,.096),k*.2)*(.65+fb(p*vec2(38.,61.))*.67);
  c=mix(c,leaf,max(1.-smoothstep(y-.002,y+.002,u.y),tree));
  c=mix(c,vec3(.80,.78,.63),band(u.y-y-.01,.026)*bank(p,t,2.+k)*(.45-k*.062));
 }
 c+=vec3(.72,.42,.13)*stars(p+vec2(-t*.022,t*.009),t,39.)*.52;
 return c;
}`,
        'Studio Caldera': `
vec3 scene(vec2 p,vec2 u,float t){
 float horizon=.34,y=u.y-horizon;
 vec2 sun=vec2(.57,.13);
 vec3 c=skyLight(p,t,sun,vec3(.79,.35,.22),vec3(.19,.31,.49));
 // Fixed sky and sun; perspective is restricted to island planes and water.
 float farX=p.x+pointerDepth(.13).x;
 float island=horizon+.035+.085*dryRidge(farX*5.+4.,42.);
 float islandMask=1.-smoothstep(island-.002,island+.002,u.y);
 c=mix(c,vec3(.35,.25,.29),islandMask*smoothstep(.04,.18,abs(farX-.20))*.8);
 if(y<0.){
  float z=.42/(.055-y);
  vec2 d=p-pointerWorld();
  float wake=pointerMotion.z*exp(-dot(d,d)*40.)*smoothstep(0.,.07,horizon-pointerMotion.y);
  vec2 q=vec2(p.x+sin(length(d)*94.-t*3.)*wake*.009,y);
  c=waterBands(q,y,t,sun,vec3(.035,.085,.14),vec3(.16,.33,.42));
  float glimmer=pow(max(0.,sin(z*39.+q.x*17.-t*1.9)),10.);
  c+=vec3(.65,.38,.19)*glimmer*band(q.x-sun.x,.09-y*.38)*.44;
 }
 for(int i=0;i<3;i++){
  float k=float(i);
  vec2 shift=pointerDepth(.22+.28*k);
  float x=p.x+shift.x,uy=u.y+shift.y;
  float edge=-.33-.13*k-.36*uy+.06*noise(vec2(uy*12.,k+3.));
  float terrain=horizon+.11+.19*dryRidge(x*(3.8+k)+k*4.,31.+k*9.)+.045*k;
  float flank=1.-smoothstep(edge-.005,edge+.005,x);
  float mask=(1.-smoothstep(terrain,terrain+.002,uy))*flank;
  float fold=noise(vec2(x*11.,uy*9.+k));
  float stratum=.5+.5*sin(uy*93.+fold*6.+x*3.);
  float pumice=smoothstep(.53,.78,.5+.5*sin(uy*34.+fold*1.8));
  float fissure=pow(1.-abs(2.*noise(vec2(x*48.+fold*2.,uy*8.))-1.),7.);
  float grit=noise(vec2(x*163.,uy*171.));
  vec3 lava=ramp(vec3(.12,.068,.071),vec3(.49,.24,.14),stratum);
  vec3 tuff=ramp(vec3(.48,.29,.19),vec3(.78,.61,.43),grit);
  vec3 land=mix(lava,tuff,pumice*.73)*(.81+.19*grit-.23*fissure);
  land+=vec3(.16,.085,.04)*band(terrain-uy,.014);
  land=mix(land,vec3(.57,.34,.30),.36-.13*k);
  c=mix(c,land,mask);
  // Whitewashed, stepped silhouettes attached to the local ridge, not floating grid noise.
  float cell=floor(x*45.+k*7.),seed=hash(vec2(cell,k+12.));
  float local=fract(x*45.+k*7.);
  float anchor=terrain-.006;
  float houseH=.012+.023*seed;
  float wall=(1.-smoothstep(.28,.44,abs(local-.5)))*smoothstep(anchor-.004,anchor+.001,uy)*(1.-smoothstep(anchor+houseH-.002,anchor+houseH,uy));
  float windows=step(.73,seed)*band(local-.5,.10)*band(uy-anchor-houseH*.50,.003);
  vec3 plaster=mix(vec3(.89,.82,.73),vec3(.62,.67,.72),smoothstep(.54,.91,local));
  c=mix(c,plaster*(1.-windows*.6),wall*flank*step(.33,seed));
 }
 // Small boat and diverging wake in the open water only.
 float boatX=fract(.17+t*.018)*.77;
 float boat=band(p.x-boatX,.025)*band(y+.087,.002);
 float stern=max(0.,boatX-p.x);
 float trail=band(abs(y+.087)-stern*.10,.0025)*exp(-stern*15.)*step(p.x,boatX);
 c+=vec3(1.,.65,.36)*boat*.91+vec3(.38,.47,.49)*trail*.32;
 return c;
}`,
        'Studio Fjord': `
vec3 scene(vec2 p,vec2 u,float t){
 vec3 c=skyLight(p,t,vec2(-.12,.14),vec3(.79,.75,.67),vec3(.24,.35,.49));
 float horizon=.265,y=u.y-horizon;
 if(y<0.) c=waterBands(p,y,t,vec2(.09,.12),vec3(.022,.079,.11),vec3(.12,.37,.41));
 float valley=pow(clamp(abs(p.x-.03)*1.07,0.,1.),.9);
 for(int i=0;i<3;i++){
  float k=float(i);float height=horizon+valley*(.37+k*.13)+dryRidge(p.x*(3.+k),k+77.)*.17-k*.041;
  float h=1.-smoothstep(height,height+.003,u.y);
  float pattern=fb(vec2(p.x*21.,p.y*39.));
  vec3 rock=mix(vec3(.35,.47,.51),vec3(.14,.22,.22),k*.49)*(.62+pattern*.57);
  float frost=smoothstep(.42,.68,u.y+pattern*.135);
  c=mix(c,mix(rock,vec3(.82,.84,.80),frost*.89),h*smoothstep(.06,.24,valley+k*.09));
 }
 c=mix(c,vec3(.74,.79,.79),band(y-.025,.036)*bank(p,t,10.)*.62);
 return c;
}`,
        'Studio Lightning': `
vec3 scene(vec2 p,vec2 u,float t){
 float y=u.y-.32;
 float flicker=pow(max(0.,sin(t*.53+1.2)),45.)*(.65+.35*sin(t*31.));
 float cloud=bank(p,t,3.)*.68+bank(p*.8+vec2(.2,.11),t,1.3)*.34;
 vec3 c=ramp(vec3(.19,.22,.34),vec3(.015,.036,.09),smoothstep(-.18,.44,p.y))+vec3(.34,.36,.57)*cloud*(.23+.79*flicker);
 float path=.29+.12*(p.y-.2)+.030*sin(31.*p.y)+.021*sin(79.*p.y)+.010*sin(187.*p.y);
 float lightning=band(p.x-path,.0025)+band(p.x-path,.024)*.26;
 float split=band(p.x-path+.40*(.19-p.y),.0016)*smoothstep(-.04,.11,p.y)*(1.-smoothstep(.14,.21,p.y));
 c+=vec3(.78,.79,1.)*(lightning+split*.61)*flicker*smoothstep(-.16,-.09,p.y)*(1.-smoothstep(.32,.42,p.y));
 if(y<0.)c=waterBands(p,y,t,vec2(path,.10),vec3(.013,.021,.052),vec3(.075,.12,.21)) + c*flicker*.14;
 for(int i=0;i<3;i++){float k=float(i);vec2 q=rotate(-.26)*p;float rain=band(fract(q.x*141.+k*.573)-.5,.017)*smoothstep(.81,.98,noise(vec2(q.x*145.,(q.y+t*.75)*49.+k)));c+=vec3(.42,.50,.66)*rain*.14;}
 return c;
}`,
        'Studio Kelp': `
vec3 scene(vec2 p,vec2 u,float t){
 float cloud=fb(p*3.+vec2(t*.042,0.));
 float light=pow(max(0.,sin(17.*(p.x+.23*u.y)/(1.17-u.y)+cloud*3.+t*.2)),6.);
 vec3 c=ramp(vec3(.005,.032,.053),vec3(.11,.53,.50),u.y*u.y)+vec3(.40,.70,.51)*light*u.y*.31;
 for(int i=0;i<9;i++){
  float k=float(i), x=(hash(vec2(k,3.))-.5)*1.8, h=.25+hash(vec2(k,8.))*.57;
  float bend=(sin(t*.44+k+u.y*5.)*.072+sin(u.y*9.+k)*.046)*u.y;
  float stem=band(p.x-x-bend,.0025)*step(u.y,h);
  float leaf=abs(p.x-x-bend-.025*sin(u.y*48.+k));
  float frond=step(leaf,.029*pow(abs(sin(u.y*48.+k)),2.))*(1.-smoothstep(h-.05,h,u.y));
  c=mix(c,vec3(.023,.15,.105)+vec3(.044,.24,.102)*hash(vec2(k,3.)), max(stem,frond)*.90);
 }
 for(int i=0;i<8;i++){float k=float(i);vec2 f=vec2(fract(t*.034+k*.13)*1.96-.98,.61+.03*sin(t*.62+k)+k*.016);vec2 d=p-f; c=mix(c,vec3(.13,.38,.41)+vec3(.45,.52,.33)*band(d.y,.001),finFish(d,t*4.+k)*.86);}
 c+=vec3(.21,.47,.43)*stars(p+vec2(.02*t,-.045*t),t,63.)*1.1;
 return c;
}`,
        'Studio Atoll': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.34)*p;
 float warp=fb(q*4.+1.)+.41*fb(q*13.+6.);
 float sand=smoothstep(-.03,.02,q.y+.18*warp+.2*sin(q.x*3.)-.22);
 float shallows=band(q.y+.18*warp+.2*sin(q.x*3.)-.22,.13);
 vec3 c=mix(vec3(.018,.20,.33),vec3(.055,.68,.63),clamp(shallows*.86+warp*.13,0.,1.));
 float caustic=band(sin(q.x*38.+sin(q.y*34.+t*.36))+sin(q.y*39.+sin(q.x*31.-t*.4)),.13);
 c+=vec3(.39,.52,.33)*caustic*pow(shallows,.55)*.33;
 float foam=band(q.y+.18*warp+.2*sin(q.x*3.)-.22+.020*sin(t*1.1-q.x*7.),.014)*(.52+.48*noise(q*113.+t));
 c=mix(c,vec3(.86,.75,.55)+vec3(.16,.10,.032)*noise(q*285.),sand);
 c=mix(c,vec3(.83,.96,.94),foam*.85);
 return c;
}`,
        'Studio Medusa': `
vec3 scene(vec2 p,vec2 u,float t){
 float haze=fb(p*5.+vec2(0.,t*.051));
 vec3 c=ramp(vec3(.016,.018,.082),vec3(.06,.14,.29),u.y)+vec3(.15,.08,.25)*haze*.44;
 for(int i=0;i<4;i++){
  float k=float(i), radius=.048+.038*k;
  vec2 q=p-vec2(-.51+.32*k+.036*sin(t*.47+k),.06+.098*sin(k*2.+t*.4));
  q.x*=1.25+.12*cos(t*1.55+k);
  float capY=max(0.,q.y*1.65);
  float r=length(vec2(q.x,capY));float cap=disc(vec2(q.x,capY),radius)*smoothstep(-.008,.015,q.y);
  vec3 hue=.57+.43*cos(vec3(.0,2.1,4.2)+k+1.1);
  c+=hue*(cap*(.11+.17*noise(q*51.))+band(r-radius,.003)*smoothstep(-.002,.01,q.y)*.54);
  for(int j=0;j<6;j++){
   float a=float(j), tendril=q.x- (a-2.5)*radius*.23 +.013*sin(q.y*38.+t*1.48+a);
   c+=hue*band(tendril,.0017)*step(q.y,0.)*exp(q.y*(9.+a))*smoothstep(-.28,-.06,q.y)*.58;
  }
 }
 c+=vec3(.32,.37,.68)*stars(p+vec2(-t*.012,-t*.021),t,70.);
 return c;
}`,
        'Studio Reef': `
vec3 scene(vec2 p,vec2 u,float t){
 vec3 c=ramp(vec3(.01,.06,.13),vec3(.07,.38,.53),u.y);
 for(int i=0;i<3;i++){
  float k=float(i), ground=.32-k*.082+dryRidge(p.x*5.+k,k)*.10;
  float z=12.+k*6., id=floor(p.x*z), seed=hash(vec2(id,k));
  float branches=sin(p.x*z*3.6+u.y*34.+seed*11.)*sin(u.y*39.-p.x*z*.6);
  float fan=(1.-smoothstep(.03+seed*.13,.055+seed*.13,u.y-ground))*step(0.,u.y-ground)*step(.24,branches);
  vec3 coral=ramp(vec3(.17,.22,.33),vec3(.7,.28,.23),k*.47)*(.52+.65*fb(p*32.));
  c=mix(c,coral,max(1.-smoothstep(ground,ground+.002,u.y),fan));
 }
 for(int i=0;i<12;i++){
  float k=float(i),seed=hash(vec2(k,44.));vec2 q=p-vec2(fract(seed+t*.034)*1.95-.975,.02+.25*seed+.019*sin(t*1.1+k));
  q*=.84+seed*.46;float mask=finFish(q,t*6.1+k);
  vec3 fish=ramp(vec3(.86,.67,.24),vec3(.33,.82,.62),seed)*(0.66+.34*cos(q.x*335.));
  c=mix(c,fish,mask*.87);
 }
 c+=vec3(.55,.75,.70)*stars(p+vec2(0.,-t*.026),t,74.)*.64;
 return c;
}`,
        'Studio Lunar': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 d=p-vec2(-.19+.018*sin(t*.09),.09);
 float r=length(d), mask=disc(d,.205);
 vec3 c=vec3(.018,.035,.09)+vec3(.27,.42,.73)*stars(p,t,88.)*1.4;
 c+=vec3(.24,.34,.50)*band(r-.208,.066)*.24;
 c=mix(c,lunar(d,.205,-.36+.16*sin(t*.15)),mask);
 vec2 sky=rotate(.23)*p;
 float dust=bank(sky,t,11.)*band(sky.y+.19,.11);
 c=mix(c,vec3(.09,.15,.29),dust*.39);
 float horizon=.15+.10*dryRidge(p.x*4.,84.);
 c=mix(c,vec3(.025,.036,.067)+.057*fb(p*41.),1.-smoothstep(horizon,horizon+.003,u.y));
 return c;
}`,
        'Studio Saturn': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.30)*(p-vec2(.04,.044));
 float rad=length(q), r=.194;
 vec2 ringQ=q/vec2(1.,.29);
 float rr=length(ringQ), rim=smoothstep(.23,.242,rr)*(1.-smoothstep(.43,.438,rr));
 float grains=sin(rr*175.+noise(ringQ*7.)*1.41)+.55*sin(rr*381.);
 vec3 c=vec3(.016,.026,.061)+vec3(.38,.52,.79)*stars(p,t,81.);
 vec3 ring=mix(vec3(.42,.27,.19),vec3(.91,.75,.51),.56+.27*grains)*(.70+.30*sin(t*.28+ringQ.x*5.));
 c=mix(c,ring,rim*.8);
 float latitude=q.y+noise(q*14.+vec2(t*.04,0.))*.013;
 float lit=smoothstep(-.19,.12,-q.x+q.y*.42)*sqrt(max(0.,1.-rad/r*.58));
 c=mix(c,vec3(.53,.39,.24)*(lit+.18)+lit*vec3(.37,.24,.09)*(sin(latitude*101.)*.14+sin(latitude*47.)*.18),disc(q,r));
 if(q.y<0.) c=mix(c,ring,rim*.93);
 return c;
}`,
        'Studio Meteor': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.44)*p;
 float veil=fb(q*8.+vec2(t*.015,0.));
 vec3 c=vec3(.014,.024,.059)+vec3(.28,.31,.61)*band(q.y+.08,.20)*pow(veil,2.)*1.27;
 c+=vec3(.82,.86,1.)*(stars(p,t,111.)+stars(p+2.7,t,62.))*.82;
 for(int i=0;i<5;i++){
  float k=float(i),a=fract(t*(.045+k*.003)+k*.273);
  vec2 d=rotate(-.35)*(p-vec2(1.16-2.3*a,-.11+.44*a+.058*k));
  float tail=band(d.y,.0019+k*.00012)*smoothstep(-.18,0.,d.x)*(1.-smoothstep(.009,.026,d.x));
  float flash=band(length(d),.007);
  c+=vec3(.45,.73,1.)*(tail*.63+flash)*sin(a*PI);
 }
 float hill=.16+dryRidge(p.x*3.4,5.)*.19;
 c=mix(c,vec3(.022,.051,.069),1.-smoothstep(hill-.002,hill+.002,u.y));
 return c;
}`,
        'Studio Corona': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=p-vec2(.02,.023);
 float r=length(q),angle=atan(q.y,q.x);
 float ridges=fb(vec2(14.*cos(angle),14.*sin(angle))+r*15.+t*.08);
 float mask=disc(q,.156);
 vec2 solar=rotate(t*.026)*q;
 float granule=noise(solar*286.+4.)*.46+fb(solar*63.+vec2(t*.15,0.))*.63;
 vec3 heat=ramp(vec3(.64,.094,.020),vec3(1.,.81,.35),clamp(granule*.9+.07,0.,1.));
 heat*=.63+.37*sqrt(max(0.,1.-r*r/.025));
 float flare=pow(max(0.,sin(angle*5.+ridges+t*.19)),6.)*band(r-.161,.091)*ridges;
 vec3 c=vec3(.025,.014,.041)+vec3(.56,.21,.11)*(band(r-.165,.068)*ridges*1.5+flare*1.31);
 c+=vec3(1.,.23,.07)*band(r-.158,.004)*(1.-mask);
 return mix(c,heat,mask);
}`,
        'Studio Opal': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.33+t*.014)*p;
 float ripple=fb(q*7.+t*.052)+.18*sin(q.x*10.+q.y*8.);
 float f=.5+.5*sin(13.*q.y+9.*ripple);
 vec3 spectrum=.58+.42*cos(vec3(.02,2.1,4.2)+f*4.2+ripple*7.);
 vec3 c=ramp(vec3(.05,.09,.15),vec3(.11,.21,.27),ripple);
 vec2 a=q*vec2(1.3,1.)+vec2(0.,.075);
 float shape=1.-smoothstep(.33,.338,length(a)+.038*sin(9.*atan(a.y,a.x)));
 float plates=smoothstep(.34,.72,fb(q*19.+f*2.))*.8;
 c=mix(c,spectrum*(.28+.68*plates)+vec3(.18,.19,.23),shape);
 c+=vec3(.92,.85,.80)*band(f-.58,.041)*shape*.35;
 c+=vec3(.44,.72,.69)*band(length(a)-.34,.053)*.34;
 return c;
}`,
        'Studio Obsidian': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.45)*p;
 float drift=fb(q*3.4+vec2(t*.036,-t*.033));
 float stone=fb(q*11.+drift*2.4);
 float ridges=sin(14.*(q.y+stone*.3)+drift*5.);
 float gold=band(ridges-.46,.045)*smoothstep(.3,.7,drift);
 float chips=smoothstep(.43,.72,noise(q*93.+7.*drift))*.065;
 vec3 c=ramp(vec3(.038,.041,.060),vec3(.16,.17,.198),stone)+chips;
 c+=vec3(.70,.45,.14)*(gold*.87+band(ridges-.52,.10)*.10);
 c+=vec3(.30,.33,.36)*band(q.x+.4*q.y-.27*sin(t*.31),.17)*(.05+.5*gold);
 return c;
}`,
        'Studio Silk': `
vec3 scene(vec2 p,vec2 u,float t){
 vec2 q=rotate(.50+.09*sin(t*.24))*p;
 float wave=q.y+.16*sin(q.x*3.6+t*.42)+.072*cos(q.x*7.5-t*.51)+fb(q*3.)*.06;
 float folds=sin(wave*29.+q.x*.7), y=cos(wave*28.+.5*sin(q.x*4.));
 float fibres=.5+.5*sin((q.x*180.+wave*28.)+fb(q*95.)*.81);
 float sheen=pow(max(0.,y),8.)*(.29+.71*band(q.x-.22*sin(t*.41),.39));
 vec3 c=ramp(vec3(.063,.059,.18),vec3(.41,.15,.38),.5+.5*folds);
 c+=vec3(.33,.45,.59)*sheen*.67+c*fibres*.13;
 return c;
}`,
        'Studio Petals': `
vec3 scene(vec2 p,vec2 u,float t){
 vec3 c=ramp(vec3(.13,.09,.24),vec3(.36,.22,.38),u.y)+vec3(.12,.19,.23)*fb(p*7.+vec2(t*.034,0.));
 for(int i=0;i<19;i++){
  float k=float(i),h=hash(vec2(k,5.1)),z=.4+h*.7;
  vec2 center=vec2((hash(vec2(k,2.))-.5)*1.85+.065*sin(t*.71+k),fract(h-t*(.027+h*.022))-.5);
  vec2 d=rotate(k+t*(.55+h))*((p-center)/(.033*z));
  d.y+=.23*sin(d.x*2.);
  float l=length(d*vec2(.7,1.)),m=1.-smoothstep(.93,1.,l);
  float vein=band(d.y-.08*sin(d.x*3.),.05)*.20;
  vec3 petal=ramp(vec3(.67,.23,.42),vec3(1.,.67,.77),.5+.5*cos(d.x-d.y));
  c=mix(c,petal*(.78+vein),m*(.50+.50*z));
 }
 return c;
}`,
        'Studio Canyon': `
// Original world-space canyon. Conservative signed-distance marching uses the
// existing Studio fragment renderer; no image, separate engine or video.
float canyonCenter(float z){return .67*sin(z*.24+.5)+.28*sin(z*.51-1.2);}
float canyonSpur(float z,float side){return .52*noise(vec2(z*.58,side*7.))+ .23*noise(vec2(z*1.8,side*9.));}
float canyonWidth(float y,float z,float side){
 float ledges=(.075+.095*noise(vec2(z*.55,side*6.)))*sin(y*5.2+1.6*noise(vec2(z*.8,y*.44)))+.035*sin(y*13.4+z*.41);
 float gullies=.18*pow(noise(vec2(z*2.9,y*.43+side*7.)),3.);
 return 1.16+.30*max(y,0.)+canyonSpur(z,side)*.95+ledges+gullies;
}
float canyonFloor(vec3 q){
 float x=abs(q.x-canyonCenter(q.z));
 return .014+.28*smoothstep(.80,1.35,x)+.018*noise(q.xz*4.);
}
float canyonDistance(vec3 q){
 float x=q.x-canyonCenter(q.z),side=step(0.,x);
 float top=2.7+.66*noise(vec2(q.z*.35,side*17.))+.38*noise(vec2(q.z*.85,side*27.));
 float wall=canyonWidth(q.y,q.z,side)-abs(x);
 return min(max(wall,q.y-top),q.y-canyonFloor(q));
}
float canyonTrace(vec3 ro,vec3 rd,float cap){
 float d=.015;
 for(int i=0;i<160;i++){
  float h=canyonDistance(ro+rd*d);
  if(h<.0035+.0011*d)return d;
  d+=max(.012,h*.52);
  if(d>cap)break;
 }
 return -1.;
}
vec3 canyonNormal(vec3 p){
 vec2 e=vec2(.004,0.);
 return normalize(vec3(canyonDistance(p+e.xyy)-canyonDistance(p-e.xyy),canyonDistance(p+e.yxy)-canyonDistance(p-e.yxy),canyonDistance(p+e.yyx)-canyonDistance(p-e.yyx)));
}
float canyonShadow(vec3 p,vec3 light){
 float shade=1.,d=.035;
 for(int i=0;i<24;i++){
  float h=canyonDistance(p+light*d);
  shade=min(shade,9.*max(0.,h)/d);
  d+=clamp(h*.5,.035,.45);
  if(h<.002||d>8.)break;
 }
 return clamp(shade,0.,1.);
}
vec3 canyonSky(vec3 rd,vec3 light,float a){
 vec3 sky=mix(vec3(.91,.67,.47),vec3(.23,.43,.67),pow(clamp(rd.y*1.65,0.,1.),.66));
 float solar=max(0.,dot(rd,light));
 sky+=vec3(.56,.30,.095)*pow(solar,18.);
 sky=mix(sky,vec3(1.,.95,.80),smoothstep(.9988,.9994,solar));
 if(rd.y>.04){
  vec2 q=rd.xz/(rd.y+.18)*1.12+vec2(.045*sin(a),.024*cos(a));
  float cloud=smoothstep(.50,.75,fb(q+vec2(4.,7.)))*smoothstep(.03,.16,rd.y);
  sky=mix(sky,vec3(.84,.72,.62)*(.72+.28*solar),cloud*.63);
 }
 return sky;
}
vec3 canyonStone(vec3 q,vec3 n,vec3 light,float shade){
 float fold=noise(q.xz*1.4)*.36+.10*sin(q.z*1.8);
 float bedding=(q.y+fold)*18.;
 float bedWave=.5+.5*sin(bedding);
 float lamina=.5+.5*sin(bedding*3.1+noise(q.xz*4.)*2.);
 float fissure=pow(1.-abs(2.*noise(vec2(q.z*9.+noise(q.xz*3.),q.y*2.2))-1.),6.);
 float seam=pow(max(0.,sin(bedding+.65)),12.);
 float grain=noise(vec2(q.z*92.+q.x*51.,q.y*85.));
 vec3 rock=mix(vec3(.43,.17,.075),vec3(.86,.43,.21),.34+.42*bedWave+.11*lamina);
 rock=mix(rock,vec3(.68,.47,.30),smoothstep(.58,.93,bedWave)*.43);
 rock*=.77+.22*grain-.24*seam-.20*fissure;
 float diffuse=max(0.,dot(n,light));
 float ambient=.28+.17*max(n.y,0.);
 vec3 color=rock*(ambient+diffuse*shade*vec3(1.05,.82,.59));
 color+=rock*vec3(.11,.18,.27)*max(0.,n.y);
 // The sediment shelf shares the same spatial material field as the walls.
 float ground=smoothstep(.42,.85,n.y)*exp(-max(q.y,0.)*2.5);
 float gravel=noise(q.xz*31.+noise(q.xz*3.)*2.);
 color=mix(color,rock*(.43+.19*gravel+.43*diffuse*shade),ground*.68);
 return color;
}
vec3 canyonFog(vec3 color,vec3 rd,float distance,vec3 light){
 float fog=1.-exp(-distance*.078);
 vec3 haze=mix(vec3(.71,.51,.37),vec3(.87,.64,.44),pow(max(0.,dot(rd,light)),3.));
 return mix(color,haze,clamp(fog,0.,.94));
}
vec3 scene(vec2 p,vec2 u,float t){
 float a=2.*PI*mod(t,30.)/30.;
 vec2 cameraShift=pointerDepth(.95);
 vec3 ro=vec3(canyonCenter(-4.)+.18+cameraShift.x*2.5,1.48+cameraShift.y*2.,-4.);
 vec3 target=vec3(canyonCenter(7.),.82,7.);
 vec3 forward=normalize(target-ro),right=normalize(cross(vec3(0.,1.,0.),forward)),up=cross(forward,right);
 vec3 rd=normalize(forward+p.x*right*1.13+p.y*up*1.13);
 vec3 light=normalize(vec3(-.44,.68,.39));
 float hit=canyonTrace(ro,rd,48.);
 float waterY=.075;
 float waterHit=rd.y<-.0001?(waterY-ro.y)/rd.y:-1.;
 if(waterHit>0.&&waterHit<48.&&(hit<0.||waterHit<hit)){
  vec3 q=ro+rd*waterHit;
  if(canyonFloor(q)<waterY){
   // Surface normals evolve in world space; the river does not scroll as a photograph.
   float w1=q.z*12.+q.x*5.-4.*a,w2=q.z*23.-q.x*8.-7.*a,w3=q.x*29.+q.z*17.-11.*a;
   vec2 local=p-pointerWorld();
   float wake=pointerMotion.z*exp(-dot(local,local)*45.)*smoothstep(.08,.30,.55-pointerMotion.y);
   float wakePhase=length(local)*100.-5.*a;
   vec3 n=normalize(vec3(.032*cos(w1)-.024*cos(w2)+.016*cos(w3)+.025*wake*sin(wakePhase),1.,.052*cos(w1)+.041*cos(w2)+.018*cos(w3)));
   vec3 reflected=reflect(rd,n);
   float reflectionHit=canyonTrace(q+vec3(0.,.025,0.),reflected,24.);
   vec3 reflection=canyonSky(reflected,light,a);
   if(reflectionHit>0.){
    vec3 rq=q+vec3(0.,.025,0.)+reflected*reflectionHit,rn=canyonNormal(rq);
    reflection=canyonFog(canyonStone(rq,rn,light,.72),reflected,reflectionHit,light);
   }
   float fresnel=.035+.69*pow(1.-clamp(dot(n,-rd),0.,1.),4.);
   vec3 base=vec3(.035,.16,.145)+vec3(.028,.075,.039)*(.5+.5*sin(w2));
   vec3 water=mix(base,mix(reflection,canyonSky(reflected,light,a),.15),fresnel);
   float sparkle=pow(max(0.,dot(reflected,light)),86.);
   water+=vec3(1.,.75,.39)*sparkle*.65;
   float brokenFoam=band(canyonFloor(q)-waterY,.009)*smoothstep(.4,.82,noise(q.xz*23.+vec2(.08*sin(a),.14*cos(a))));
   water=mix(water,vec3(.62,.67,.51),brokenFoam*.35);
   return canyonFog(water,rd,waterHit,light);
  }
 }
 if(hit<0.)return canyonSky(rd,light,a);
 vec3 q=ro+rd*hit,n=canyonNormal(q);
 vec3 c=canyonStone(q,n,light,canyonShadow(q+n*.012,light));
 return canyonFog(c,rd,hit,light);
}`,
        'Studio Snowfall': `
vec3 scene(vec2 p,vec2 u,float t){
 float a=2.*PI*mod(t,30.)/30.;
 vec3 c=ramp(vec3(.83,.88,.90),vec3(.23,.39,.55),smoothstep(.18,1.,u.y));
 vec2 sun=p-vec2(-.59,.23)+pointerDepth(.03);
 c+=vec3(.44,.38,.26)*exp(-length(sun)*6.)*.45;
 // Distinct distant ridges, shaded gullies and wind-scoured snow on exposed rock.
 for(int i=0;i<2;i++){
  float k=float(i),x=p.x+pointerDepth(.07+.07*k).x;
  float crest=.49-.055*k+.22*dryRidge(x*(3.7+k*1.6)+k*7.,99.+k);
  float gullies=1.-abs(2.*noise(vec2(x*31.+4.*noise(vec2(x*6.,u.y*7.)),u.y*9.+k))-1.);
  float snowline=.52+.045*noise(vec2(x*21.,5.+k));
  float crust=smoothstep(snowline-.05,snowline+.09,u.y+.045*gullies);
  vec3 rock=ramp(vec3(.29,.40,.48),vec3(.48,.59,.65),.4+.6*gullies);
  vec3 mountain=mix(rock,vec3(.88,.93,.96)*(.84+.16*gullies),crust);
  c=mix(c,mix(mountain,vec3(.72,.80,.85),.37-.17*k),1.-smoothstep(crest-.002,crest+.002,u.y));
 }
 for(int i=0;i<5;i++){
  float k=float(i),density=16.+k*3.;
  vec2 shift=pointerDepth(.20+.18*k);
  float x=p.x+k*.71+shift.x, layerY=u.y+shift.y;
  float ground=.48-k*.104+.065*dryRidge(x*4.,77.+k);
  float cell=floor(x*density);
  float seed=hash(vec2(cell,k+11.));
  float height=.085+k*.034+.085*seed;
  float trunkX=(fract(x*density)-.5)/density;
  vec2 mouseDelta=p-pointerWorld();
  float breeze=pointerMotion.z*exp(-dot(mouseDelta,mouseDelta)*18.)*(pointerMotion.x-.5)*.24;
  float wind=.23*sin(a+k)+.12*sin(3.*a+seed*4.)+breeze;
  vec2 q=vec2(trunkX,layerY-ground);
  float tree=remasterTree(q,height,seed,wind,1.);
  // Separate bark, needles and irregular loaded branch caps.
  float v=clamp(q.y/height,0.,1.);
  float bark=band(q.x-wind*v*v*.14*height,.0035)*(1.-v);
  float twig=noise(vec2(q.x*241.,q.y*321.+seed*21.));
  vec3 needles=ramp(vec3(.49,.63,.69),vec3(.052,.15,.19),k*.24)*(.78+.27*twig);
  needles=mix(needles,vec3(.27,.20,.16),bark*.42);
  float snowCap=clamp(tree-1.,0.,1.)*(.76+.24*twig);
  vec3 snowLight=mix(vec3(.67,.79,.87),vec3(.96,.97,.94),smoothstep(-.02,.02,-q.x));
  vec3 treeColor=mix(needles,snowLight,snowCap*.96);
  float terrain=1.-smoothstep(ground,ground+.002,layerY);
  float drift=noise(vec2(x*12.,layerY*48.+k));
  float powder=noise(vec2(x*190.,layerY*160.));
  vec3 snowbank=ramp(vec3(.40,.54,.64),vec3(.85,.91,.94),.34+.48*drift+.12*powder);
  snowbank*=.84+.16*smoothstep(-.032,0.,layerY-ground);
  c=mix(c,snowbank,terrain);
  c=mix(c,treeColor,clamp(tree,0.,1.));
  float mist=band(layerY-ground-.024,.055)*smoothstep(.30,.73,fb(vec2(x*6.+.16*sin(a),u.y*17.)));
  c=mix(c,vec3(.73,.82,.86),mist*(.20-.025*k));
  vec2 flakePos=p+shift+vec2(breeze*.035,0.);
  c+=vec3(.93,.97,1.)*remasterSnow(flakePos,a,85.-k*12.,5.+k*3.,k+12.)*(.25+k*.11);
 }
 return c;
}`,
        'Studio Fireflies': `
float hollowTrunk(vec2 q,float h,float seed){
 float v=q.y/h;
 float bend=h*(.055*sin(v*2.5+seed)+.025*v*v);
 float trunkWidth=h*(.032-.019*clamp(v,0.,1.));
 float trunk=(1.-smoothstep(trunkWidth,trunkWidth+.002,abs(q.x-bend)))*step(0.,v)*step(v,1.);
 float branches=0.;
 for(int i=0;i<3;i++){
  float k=float(i),height=.36+.19*k;
  float side=mod(k+floor(seed*7.),2.)<.5?-1.:1.;
  float bx=(q.x-bend)*side/h;
  float line=height+bx*(.8+.32*seed);
  branches=max(branches,(1.-smoothstep(.009,.021,abs(v-line)))*smoothstep(0.,.025,bx)*(1.-smoothstep(.21,.34,bx)));
 }
 float canopy=0.;
 for(int i=0;i<4;i++){
  float k=float(i),r=hash(vec2(seed*13.,k+1.));
  vec2 center=vec2(bend+(k-1.5)*h*.125,h*(.72+.18*r));
  vec2 leafQ=(q-center)/vec2(h*(.16+.04*r),h*(.18+.04*r));
  float irregular=.14*(noise(q*vec2(115.,95.)+seed*13.+k)-.5);
  canopy=max(canopy,1.-smoothstep(.82+irregular,1.+irregular,length(leafQ)));
 }
 float leaves=smoothstep(.28,.65,noise(q*vec2(175.,190.)+seed*9.));
 return max(max(trunk,branches*.88),canopy*(.78+.22*leaves));
}
float hollowGrass(vec2 q,float seed){
 float v=q.y;
 float blade=abs(q.x-(.018+.016*seed)*v*v*sin(seed*19.));
 return (1.-smoothstep(.0012,.0038,blade))*step(0.,v)*step(v,1.);
}
// Near woodland geometry: tapered trunks, flared roots and a forked
// branch canopy. All masks share the same world coordinates and depth.
vec4 hollowOldTree(vec2 q,float seed,float a,float localWind){
 float y=clamp(q.y,0.,1.);
 float bend=.040*sin(y*5.+seed)+.012*sin(a+seed)*y*y;
 bend+=localWind*y*y*.018;
 float rootFlare=.080*exp(-max(q.y,0.)*12.);
 float width=.082-.037*y+rootFlare;
 float x=q.x-bend;
 float trunk=1.-smoothstep(width-.002,width+.003,abs(x));
 float root=0.;
 for(int i=0;i<3;i++){
  float k=float(i),side=mod(k+seed,2.)<1.?-1.:1.;
  float spread=.13+.067*k;
  float curve=.075*(1.-smoothstep(.00,spread,abs(x)));
  float mask=(1.-smoothstep(.007,.018,abs(q.y-curve)))*step(0.,x*side)*(1.-smoothstep(spread-.03,spread,abs(x)));
  root=max(root,mask);
 }
 float limbs=0., canopy=0.;
 for(int i=0;i<3;i++){
  float k=float(i),side=mod(k+seed,2.)<1.?-1.:1.;
  float bx=x*side;
  float branchY=.57+.13*k+bx*(.60+.16*k)-.22*bx*bx+.018*sin(bx*15.+seed)*smoothstep(0.,.20,bx);
  float taper=.030*(1.-clamp(bx/.38,0.,1.))+.004;
  float arm=(1.-smoothstep(taper,taper+.003,abs(q.y-branchY)))*smoothstep(0.,.025,bx)*(1.-smoothstep(.31,.38,bx));
  limbs=max(limbs,arm);
  vec2 leafQ=(vec2(bx,q.y)-vec2(.31,.57+.13*k+.31*(.60+.16*k)))/vec2(.135,.095);
  float edge=.16*(noise(q*vec2(61.,72.)+seed+k)-.5);
  canopy=max(canopy,(1.-smoothstep(.68+edge,1.+edge,length(leafQ)))*smoothstep(.22,.58,noise(q*vec2(155.,185.)+k)));
 }
 float barkGrain=fb(vec2(x*88.+noise(vec2(x*22.,q.y*7.))*2.,q.y*6.+seed));
 float groove=pow(1.-abs(2.*noise(vec2(x*115.+.8*noise(q*12.),q.y*5.+seed))-1.),6.);
 float light=smoothstep(-width,width,-x);
 vec3 bark=mix(vec3(.022,.032,.029),vec3(.133,.112,.078),light*.68+.22*barkGrain);
 bark*=.68+.46*barkGrain-.23*groove;
 float moss=smoothstep(.43,.69,fb(q*vec2(52.,27.)+seed))*exp(-max(q.y,0.)*2.7);
 bark=mix(bark,vec3(.076,.124,.061),moss*.65);
 float wood=max(trunk,max(root,limbs))*step(-.045,q.y);
 vec3 leaves=mix(vec3(.016,.043,.027),vec3(.048,.102,.056),noise(q*vec2(55.,65.)+seed));
 return vec4(mix(leaves,bark,wood),max(wood,canopy*.92));
}
float hollowFern(vec2 q,float a,float seed,float breeze){
 float mask=0.;
 for(int i=0;i<5;i++){
  float k=float(i),angle=(k-2.)*.37+.09*sin(a+seed+k)+breeze*.12;
  vec2 r=rotate(angle)*q;
  float y=r.y;
  float mid=.07*y*y;
  float leafWidth=.19*sin(PI*clamp(y,0.,1.));
  float ribs=fract(y*10.+abs(r.x)*2.5);
  float leaflet=(1.-smoothstep(leafWidth*.72,leafWidth+.015,abs(r.x-mid)))
    *smoothstep(.16,.33,ribs)*(1.-smoothstep(.65,.94,ribs));
  float stem=1.-smoothstep(.012,.026,abs(r.x-mid));
  mask=max(mask,max(stem,leaflet)*step(.02,y)*step(y,1.));
 }
 return mask;
}
vec3 scene(vec2 p,vec2 u,float t){
 float a=2.*PI*mod(t,30.)/30.;
 vec2 moon=p-vec2(.19,.31)+pointerDepth(.04);
 vec3 c=ramp(vec3(.105,.205,.23),vec3(.009,.020,.051),u.y);
 c+=vec3(.28,.39,.52)*exp(-length(moon)*7.)*.48;
 c=mix(c,lunar(moon,.046,.68),disc(moon,.046));
 float starsStill=stars(p,0.,112.);
 c+=vec3(.49,.65,.82)*starsStill*smoothstep(.52,.9,u.y)*(.85+.15*sin(a));
 float opening=.24+.075*sin(u.y*6.);
 // Narrow shafts are broken by the canopy; no full-frame lens distortion.
 float ray=band(p.x-.19+(u.y-.81)*.44,.085)+band(p.x-.12+(u.y-.81)*.69,.037)*.55;
 float moonMist=ray*band(u.y-.51,.29)*(.50+.50*noise(vec2(p.x*13.+.1*sin(a),u.y*7.)));
 c+=vec3(.11,.18,.23)*moonMist*.50;
 for(int i=0;i<5;i++){
  float k=float(i),density=7.8+k*1.1;
  vec2 shift=pointerDepth(.20+.18*k);
  float x=p.x+k*.77+shift.x,layerY=u.y+shift.y;
  float ground=.49-k*.089+.064*dryRidge(x*3.1,14.+k);
  // Neighbor cells overlap, so the crowns and limbs are never cut at cell edges.
  float cell=floor(x*density);
  float cover=0.; vec3 treeColor=vec3(0.);
  vec3 foliage=ramp(vec3(.19,.32,.35),vec3(.026,.078,.062),k*.23);
  for(int j=-1;j<=1;j++){
   float id=cell+float(j),seed=hash(vec2(id,k+2.));
   float anchor=(id+.25+.5*seed)/density;
   float localX=x-anchor;
   float rootGround=.49-k*.089+.064*dryRidge(anchor*3.1,14.+k);
   float h=.13+k*.026+.105*seed;
   vec2 treeQ=vec2(localX,layerY-rootGround);
   float wind=.16*sin(a+k)+.09*sin(2.*a+seed);
   float conifer=remasterTree(treeQ,h,seed,wind,0.);
   float hardwood=hollowTrunk(treeQ,h*1.18,seed);
   float tree=clamp(mix(conifer,hardwood,step(.56,seed)),0.,1.);
   float rim=band(abs(localX)-h*.018,.006)*smoothstep(.12,.75,treeQ.y/h);
   vec3 bark=foliage*(.78+.16*noise(vec2(x*90.,layerY*83.)))+vec3(.04,.06,.055)*rim;
   if(tree>cover){cover=tree;treeColor=bark;}
  }
  float side=smoothstep(opening-.04,opening+.08,abs(p.x+.08*sin(u.y*9.)));
  float groundMask=1.-smoothstep(ground-.005,ground+.005,layerY);
  float moss=.7*fb(vec2(x*13.,layerY*23.))+.3*noise(vec2(x*75.,layerY*83.));
  vec3 floorColor=mix(foliage*.52,foliage*.82,smoothstep(.28,.75,moss));
  c=mix(c,floorColor,groundMask);
  c=mix(c,treeColor,cover*mix(.30,1.,side));
  float mist=band(layerY-ground-.022,.049)*smoothstep(.37,.72,fb(vec2(x*5.+.10*sin(a),u.y*15.)));
  c=mix(c,vec3(.20,.31,.34),mist*(.20-.021*k));
 }
 // The clearing receives a second, depth-local shaft over the distant
 // trees. The near trees and ferns are composed after it and occlude it.
 float clearingLight=moonMist*(1.-smoothstep(.19,.56,abs(p.x)))*band(u.y-.44,.34);
 c+=vec3(.055,.105,.115)*clearingLight*.65;
 // A perspective woodland path: the floor material becomes finer with
 // distance, with irregular banks and moonlit moss instead of a flat strip.
 vec2 fg=p+pointerDepth(.96);
 float pathY=u.y+pointerDepth(.85).y;
 float pathCenter=.047*sin(pathY*13.)-.065*sin(pathY*5.);
 float pathWidth=.024+.28*pow(1.-clamp(pathY/.37,0.,1.),1.65);
 float pathZ=.24/max(.025,.37-pathY);
 vec2 pathUV=vec2((fg.x-pathCenter)*pathZ,pathZ);
 float pathRough=.015*(noise(pathUV*13.)-.5);
 float pathMask=smoothstep(-.018,.014,pathWidth-abs(fg.x-pathCenter)+pathRough)*(1.-smoothstep(.25,.36,pathY));
 float pathGrain=.65*fb(pathUV*vec2(11.,6.))+.35*noise(pathUV*35.);
 float pathLight=exp(-abs(fg.x-pathCenter)*4.)*(.44+.56*clearingLight);
 vec3 pathColor=mix(vec3(.028,.052,.044),vec3(.107,.143,.117),.36+.34*pathGrain+.20*pathLight);
 c=mix(c,pathColor,pathMask*.84);
 float floorEdge=.105+.055*noise(vec2(fg.x*5.,31.));
 float grassX=fg.x*72.;
 float seed=hash(vec2(floor(grassX),31.));
 float grassH=.038+.075*seed;
 vec2 grassQ=vec2((fract(grassX)-.5)/72.,(u.y-floorEdge)/grassH);
 float breeze=pointerMotion.z*exp(-dot(p-pointerWorld(),p-pointerWorld())*23.)*(pointerMotion.x-.5);
 grassQ.x+=grassQ.y*grassQ.y*(.009*sin(a+seed*7.)+.013*breeze);
 float grass=hollowGrass(grassQ,seed)*smoothstep(.20,.64,abs(fg.x+.075*sin(u.y*9.)));
 c=mix(c,vec3(.023,.078,.050)+vec3(.045,.075,.032)*seed,grass*.86);
 // Ferns are independently animated, rooted outside the central walking
 // corridor. Vary scale and silhouette by world cell, not by frame.
 float fernX=fg.x*9.;
 float fernCell=floor(fernX);
 float fernSeed=hash(vec2(fernCell,91.));
 float fernBase=.040+.045*fernSeed;
 float fernHeight=.10+.10*fernSeed;
 vec2 fernQ=vec2((fract(fernX)-.5)*1.75,(u.y-fernBase)/fernHeight);
 float fern=hollowFern(fernQ,a,fernSeed,breeze)*step(.25,abs(fg.x))*step(.38,fernSeed);
 vec3 fernColor=mix(vec3(.018,.056,.033),vec3(.105,.205,.086),smoothstep(.04,.84,fernQ.y));
 c=mix(c,fernColor,fern*.90);
 // Two near trunks frame the clearing. Render them before the firefly
 // sprites, retaining a mask for depth-dependent particle occlusion.
 vec2 nearP=p+pointerDepth(1.);
 float aspectEdge=min(.95,.43*resolution.x/resolution.y);
 vec4 leftTree=hollowOldTree(vec2(nearP.x+aspectEdge,u.y+.018),3.,a,breeze);
 vec4 rightTree=hollowOldTree(vec2(nearP.x-aspectEdge*.96,u.y-.013),6.,a,breeze);
 float treeOcclusion=max(leftTree.a,rightTree.a);
 c=mix(c,leftTree.rgb,leftTree.a);
 c=mix(c,rightTree.rgb,rightTree.a);
 for(int i=0;i<32;i++){
  float k=float(i),seed=hash(vec2(k,9.)),z=.35+.65*hash(vec2(k,17.));
  float phase=k*2.399;
  vec2 center=vec2(hash(vec2(k,3.))*1.65-.825+.055*sin(a*(1.+floor(seed*3.))+phase),
    -.40+seed*.58+.035*sin(2.*a+phase)+.014*cos(5.*a+k));
  vec2 attract=pointerWorld()-center;
  center+=attract*exp(-dot(attract,attract)*4.)*(.30*pointerMotion.z*z);
  vec2 d=p+pointerDepth(.4+.6*z)-center;
  // Short flashes with quiet intervals, varied by depth and seed.
  float pulse=pow(.5+.5*sin(a*(3.+floor(seed*6.))+phase),7.);
  float pause= smoothstep(.20,.52,.5+.5*sin(a*(1.+floor(seed*2.))+phase*.67));
  float blink=.045+.955*pulse*pause;
  float radius=.0020+.0035*z;
  float core=exp(-dot(d,d)/(radius*radius));
  float halo=exp(-length(d)/(.012+.017*z));
  float ambient=exp(-length(d)/(.040+.018*z));
  vec3 lantern=ramp(vec3(.64,.92,.28),vec3(1.,.83,.35),seed);
  float visibility=1.-treeOcclusion*(1.-smoothstep(.77,.98,z));
  c+=lantern*blink*(core*.86+halo*.23+ambient*.035)*z*visibility;
 }
 return c;
}`
    };
    const library = { optics, scenes };
    if (typeof module !== 'undefined' && module.exports) module.exports = library;
    else root.OpsisStudioLandscapes = library;
})(globalThis);
