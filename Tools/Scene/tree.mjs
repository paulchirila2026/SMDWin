globalThis.document={createElementNS:()=>({addEventListener(){},removeEventListener(){},set src(v){},style:{}}),createElement:()=>({addEventListener(){},style:{}})};globalThis.Image=class{addEventListener(){}};globalThis.self=globalThis;globalThis.window=globalThis;
const {Tree,TreePreset}=await import('/home/claude/gx/package/build/ez-tree.es.js');import fs from 'fs';
const J=o=>JSON.parse(JSON.stringify(o));
function make(name,base,mut,seed){const t=new Tree();const o=J(TreePreset[base]);mut(o);if(seed!=null)o.seed=seed;t.options.copy?t.options.copy(o):Object.assign(t.options,o);t.generate();
 const out={};for(const [k,m] of [['b',t.branchesMesh],['l',t.leavesMesh]]){const g=m.geometry;const p=g.attributes.position.array,n=g.attributes.normal.array,u=g.attributes.uv.array,i=g.index.array;
  fs.writeFileSync(`../trees/${name}.${k}.bin`,Buffer.concat([Buffer.from(new Uint32Array([p.length/3,i.length]).buffer),Buffer.from(new Float32Array(p).buffer),Buffer.from(new Float32Array(n).buffer),Buffer.from(new Float32Array(u).buffer),Buffer.from(new Uint32Array(i).buffer)]));out[k]=[p.length/3,i.length/3]}
 let mx=0,r=0;const p=t.leavesMesh.geometry.attributes.position.array;for(let i=0;i<p.length;i+=3){mx=Math.max(mx,p[i+1]);r=Math.max(r,Math.hypot(p[i],p[i+2]))}console.log(name,out,'h',mx.toFixed(1),'r',r.toFixed(1))}
fs.mkdirSync('../trees',{recursive:true});console.log(Object.keys(TreePreset));
make('oak','Oak Medium',o=>{},null);make('oak2','Oak Small',o=>{},null);
make('pine','Pine Medium',o=>{o.branch.start[1]=.45;o.branch.children[0]=46;o.branch.angle[1]=78;o.branch.gnarliness[1]=.16;o.branch.gnarliness[0]=.09;o.leaves.size=2.1;o.leaves.count=22},null);
make('cypress','Pine Medium',o=>{o.branch.start[1]=.04;o.branch.children[0]=150;o.branch.angle[1]=24;o.branch.length[0]=46;o.branch.length[1]=9;o.branch.gnarliness[1]=.06;o.branch.gnarliness[0]=.02;o.branch.radius[1]=.12;o.branch.sections[1]=5;o.branch.segments[1]=3;o.leaves.count=13;o.leaves.size=2.6;o.leaves.angle=22;o.leaves.start=.12},7);
make('olive','Ash Small',o=>{},null);make('ash','Ash Medium',o=>{},null);
make('bush1','Bush 1',o=>{},null);make('bush2','Bush 2',o=>{},null);make('bush3','Bush 3',o=>{},null);
