const fs=require('fs'),cp=require('child_process');const W=2048;
const T=fs.readFileSync('g3-silhouette.rgb');
const g=new Float32Array(W*W);for(let k=0;k<W*W;k++)g[k]=(T[k*3]+T[k*3+1]+T[k*3+2])/765;
let b=[W,W,0,0];for(let y=0;y<W;y++)for(let x=0;x<W;x++)if(g[y*W+x]>0.5){b[0]=Math.min(b[0],x);b[1]=Math.min(b[1],y);b[2]=Math.max(b[2],x);b[3]=Math.max(b[3],y)}
console.log('gemini sil bbox',b);
// my silhouette from layers (crop coords +229,+233)
const M=fs.readFileSync(process.argv[2]); // raw rgba 1590
const S=1590;let mb=[S,S,0,0];for(let y=0;y<S;y++)for(let x=0;x<S;x++)if(M[(y*S+x)*4+3]>127){mb[0]=Math.min(mb[0],x);mb[1]=Math.min(mb[1],y);mb[2]=Math.max(mb[2],x);mb[3]=Math.max(mb[3],y)}
console.log('my sil bbox (abs)',[mb[0]+229,mb[1]+233,mb[2]+229,mb[3]+233]);
// overlap IoU in abs coords
let inter=0,uni=0,onlyG=0,onlyM=0;for(let y=0;y<S;y++)for(let x=0;x<S;x++){const m=M[(y*S+x)*4+3]>127,gg=g[(y+233)*W+x+229]>0.5;if(m&&gg)inter++;if(m||gg)uni++;if(gg&&!m)onlyG++;if(m&&!gg)onlyM++}
console.log('IoU',(inter/uni).toFixed(4),'only gemini px',onlyG,'only mine px',onlyM);
// overlay image: mine red channel, gemini green channel (abs crop 1590)
const ov=Buffer.alloc(S*S*3);for(let y=0;y<S;y++)for(let x=0;x<S;x++){const k=(y*S+x)*3;ov[k]=M[(y*S+x)*4+3];ov[k+1]=Math.round(g[(y+233)*W+x+229]*255);ov[k+2]=0}
fs.writeFileSync('ov.raw',ov);cp.execFileSync('ffmpeg',['-v','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s',S+'x'+S,'-i','ov.raw','sil-overlay.png']);
// gemini notification icons, same fit rule as mine (bbox into 20/24 live area)
function icon(dn,live){const bw=b[2]-b[0]+1,bh=b[3]-b[1]+1,bs=Math.max(bw,bh),sc=bs/live,ox=b[0]+bw/2-dn/2*sc,oy=b[1]+bh/2-dn/2*sc;const out=Buffer.alloc(dn*dn*4);
 for(let j=0;j<dn;j++)for(let i=0;i<dn;i++){let s=0,n=0;const x0=ox+i*sc,y0=oy+j*sc;for(let yy=Math.floor(y0);yy<Math.ceil(y0+sc);yy++)for(let xx=Math.floor(x0);xx<Math.ceil(x0+sc);xx++){const w=(Math.min(x0+sc,xx+1)-Math.max(x0,xx))*(Math.min(y0+sc,yy+1)-Math.max(y0,yy));if(w<=0)continue;s+=w*((xx>=0&&yy>=0&&xx<W&&yy<W)?Math.min(1,Math.max(0,(g[yy*W+xx]-0.1)/0.8)):0);n+=w}
 const k=(j*dn+i)*4;out[k]=out[k+1]=out[k+2]=255;out[k+3]=Math.round(s/n*255)}return out}
for(const [d,m] of [['mdpi',1],['hdpi',1.5],['xhdpi',2],['xxhdpi',3],['xxxhdpi',4]]){const s=24*m;fs.mkdirSync('gsil/drawable-'+d,{recursive:true});fs.writeFileSync('t.raw',icon(s,20*m));cp.execFileSync('ffmpeg',['-v','error','-y','-f','rawvideo','-pix_fmt','rgba','-s',s+'x'+s,'-i','t.raw','gsil/drawable-'+d+'/ic_stat_laterna.png'])}
