import { useEffect, useRef } from 'react';
import { useReducedMotion } from '../hooks/hooks';

type V = [number, number, number];
type Face = {points: V[]; color:string; glow:boolean};
// Local geometry in millimetres, with the nose pointing down positive Z.
const ink='#100d15', black='#211720', steel='#51424c', iron='#372831', ruby='#992027', red='#ed4439', gold='#d79b60', ivory='#fff0cd';
function build(side:number):Face[] {
  const faces:Face[] = [];
  const add = (color:string, ...v:V[]) => faces.push({color,points:v.map(([x,y,z])=>[side*x,y,z]),glow:color==='#ffcf72'});
  const crest:V=[0,-88,14], temple:V=[78,-40,2], jaw:V=[60,57,15], chin:V=[0,109,32];
  // Ears, curled horns with longitudinal facets and brass collars.
  add(ink,[55,-6,1],[113,-41,-15],[96,10,-5],[63,37,6]);
  add(ruby,[75,3,4],[106,-32,-12],[91,6,0],[66,28,6]);
  add(black,[71,13,5],[97,-18,-7],[87,5,0]);
  const horn:V[]=[[47,-53,12],[65,-74,19],[77,-94,26],[83,-118,28],[81,-140,23]];
  const radius=[19,15,10,5,0];
  for(let i=0;i<4;i++){
    const ring=(k:number,j:number):V=>{
      const [x,y,z]=horn[k],r=radius[k];
      return [x+j*r,y+j*r*(.76-.18*k),z+(1-Math.abs(j))*r];
    };
    add(i===0?gold:iron,ring(i,-1),ring(i,0),ring(i+1,0),ring(i+1,-1));
    add(i===0?'#905033':ink,ring(i,0),ring(i,1),ring(i+1,1),ring(i+1,0));
    add(i===0?ivory:'#cd8673',ring(i,-1),ring(i,-.84),ring(i+1,-.84),ring(i+1,-1));
  }
  add(ink,crest,[53,-78,8],temple,[84,14,8],jaw,[35,96,19],chin,[0,0,45]);
  add(steel,crest,[53,-78,8],[26,-61,37],[0,-53,49]);
  add(black,[53,-78,8],temple,[33,-33,42],[26,-61,37]);
  add(iron,crest,[0,-53,49],[26,-61,37],[33,-33,42],[0,-9,54]);
  add(ink,[0,-73,38],[34,-59,36],[10,-49,49],[0,-15,54]);
  add(ruby,[0,-66,42],[12,-57,47],[0,-33,55]);
  add(gold,[0,-64,44],[4,-57,48],[0,-41,53]);
  add(black,[0,-9,54],[50,-51,31],[86,-61,5],[69,-18,23],[14,12,48]);
  add(steel,[0,-10,55],[48,-50,33],[83,-59,6],[44,-36,45]);
  add(ruby,[2,-8,56],[44,-36,45],[78,-52,18],[54,-28,44],[12,1,54]);
  add(red,[8,-7,56],[56,-36,41],[25,-16,54]);
  add(ink,[9,2,53],[61,-25,35],[70,-14,27],[53,13,39],[21,23,50]);
  add('#ffcf72',[15,3,54],[58,-15,40],[46,3,48],[27,9,54]);
  add('#fffbe2',[18,3,54],[52,-11,43],[40,2,50],[28,7,54]);
  add(iron,temple,[85,9,8],[54,44,35],[22,29,60],[20,16,54],[58,4,40]);
  add(steel,[83,-3,13],[54,23,47],[24,28,57],[50,12,45]);
  add(black,[83,-3,13],[78,26,15],[54,44,35],[54,23,47]);
  add(ruby,[81,13,15],[68,40,23],[37,45,50],[53,33,43]);
  add(ink,[0,38,62],[55,43,41],[41,75,39],[0,91,39]);
  add(steel,[0,-9,56],[15,18,57],[0,33,76]);
  add(black,[0,33,76],[15,18,57],[30,35,58],[0,47,62]);
  add(ink,[6,42,66],[20,31,64],[27,37,61]);
  add(iron,[0,46,64],[26,39,60],[54,42,46],[25,52,57],[0,55,63]);
  add(ruby,[0,52,63],[50,43,47],[25,55,58],[0,57,61]);
  for(let i=0;i<3;i++){
    const x=i*9,y=57-i*1.2,z=60-i*1.5;
    add(i===2?gold:ivory,[x+1,y,z],[x+9,y-1,z-1],[x+5,y+9,z]);
    add(gold,[x,77-i*2,z-5],[x+5,68-i*2,z-3],[x+9,77-i*2,z-6]);
  }
  add(black,[0,78,55],[38,69,47],[65,43,24],[48,82,24],chin);
  add(iron,[0,83,54],[29,79,45],[15,103,38],chin);
  add(steel,[0,83,54],[34,76,43],[0,92,53]);
  add('#892b2c',[0,101,44],[21,88,43],chin);
  add(gold,[28,51,57],[45,44,48],[41,62,54],[27,76,64]);
  add(ivory,[28,51,57],[37,48,54],[35,62,59],[27,76,64]);
  add(gold,[42,69,46],[56,57,41],[69,29,50],[61,63,43],[49,77,44]);
  add(ivory,[42,69,46],[56,57,41],[69,29,50],[55,66,47]);
  return faces;
}
// The halves are drawn face by face in turn (left, its mirror on the right, …), not one whole half after the other:
// otherwise the right half's dark outline lies over the left half along the middle and draws a seam down the face.
const left=build(-1), right=build(1);
const faces:Face[]=left.flatMap((f,i)=>[f,right[i]]);

function draw(ctx:CanvasRenderingContext2D, yaw:number, pitch:number) {
  const c=Math.cos(yaw),s=Math.sin(yaw),a=Math.cos(pitch),b=Math.sin(pitch);
  ctx.clearRect(0,0,600,600);
  for(const face of faces){
    ctx.beginPath();
    for(const [x,y,z] of face.points){
      const d=z-25, rx=x*c+d*s, rz=d*c-x*s, ry=y*a+rz*b;
      const k=2.02*510/(510-rz*a+y*b);
      ctx.lineTo(300+rx*k,327+ry*k);
    }
    ctx.closePath();
    ctx.fillStyle=ctx.strokeStyle=face.color;
    if(face.glow){ctx.shadowColor='#ff512e';ctx.shadowBlur=20;}
    ctx.fill();ctx.lineWidth=.85;ctx.stroke();
    if(face.glow)ctx.shadowBlur=0;
  }
}

export function OniSculpture({intro=false}:{intro?:boolean}){
  const ref=useRef<HTMLCanvasElement>(null);
  const reduced=useReducedMotion();
  useEffect(()=>{
    const el=ref.current!,ctx=el.getContext('2d');
    if(!ctx)return;
    let frame=0,x=intro ? -.38 : 0,y=intro ? .19 : 0,tx=0,ty=0;
    function render(){
      x+=(tx-x)*.16; y+=(ty-y)*.16;
      draw(ctx!,x,y);
      frame=Math.abs(tx-x)+Math.abs(ty-y)>.001?requestAnimationFrame(render):0;
    }
    function look(dx:number,dy:number){
      tx=dx;ty=dy;
      if(!frame)frame=requestAnimationFrame(render);
    }
    function move(e:PointerEvent){
      const r=el.getBoundingClientRect();
      if (r.bottom < 0 || r.top > window.innerHeight) return;
      look(.38*Math.tanh((e.clientX-r.left-r.width/2)/320),.24*Math.tanh((e.clientY-r.top-r.height/2)/220));
    }
    const reset=()=>look(0,0);
    if(reduced || (!intro && localStorage.getItem('akuma.follow') === '0')){draw(ctx,0,0);return;}
    render();
    if(!intro){window.addEventListener('pointermove',move);document.documentElement.addEventListener('pointerleave',reset);}
    return ()=>{cancelAnimationFrame(frame);window.removeEventListener('pointermove',move);document.documentElement.removeEventListener('pointerleave',reset);};
  },[intro,reduced]);
  return <canvas className={intro?'intro-oni':'panel-oni'} width={600} height={600} ref={ref} aria-hidden="true"/>;
}
