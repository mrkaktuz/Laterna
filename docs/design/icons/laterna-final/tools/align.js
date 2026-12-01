const fs=require('fs');const W=2048;
const load=f=>fs.readFileSync(f);
const O=load('src.rgb'),A=load('g1-full-bleed.rgb'),B=load('g2-l-on-green.rgb');
const isLdark=(b,i)=>Math.max(b[i],b[i+1],b[i+2])>75;
const isLgreen=(b,i)=>!(b[i+1]>180&&b[i]<120&&b[i+2]<120);
function bbox(b,f,x0=0,y0=0,x1=W,y1=W){let a=[W,W,0,0];for(let y=y0;y<y1;y++)for(let x=x0;x<x1;x++){const i=(y*W+x)*3;if(f(b,i)){a[0]=Math.min(a[0],x);a[1]=Math.min(a[1],y);a[2]=Math.max(a[2],x);a[3]=Math.max(a[3],y);}}return a}
const bo=bbox(O,isLdark,240,240,1800,1800), ba=bbox(A,isLdark,20,20,2028,2028), bb=bbox(B,isLgreen,4,4,2044,2044);
console.log('bbox O',bo,'A',ba,'B',bb);
// bilinear sample
const smp=(b,x,y,c)=>{if(x<0||y<0||x>=W-1||y>=W-1)return 0;const x0=x|0,y0=y|0,fx=x-x0,fy=y-y0;const g=(xx,yy)=>b[(yy*W+xx)*3+c];return g(x0,y0)*(1-fx)*(1-fy)+g(x0+1,y0)*fx*(1-fy)+g(x0,y0+1)*(1-fx)*fy+g(x0+1,y0+1)*fx*fy};
// collect L sample points from original (strong L pixels)
const pts=[];for(let y=bo[1];y<=bo[3];y+=3)for(let x=bo[0];x<=bo[2];x+=3){const i=(y*W+x)*3;if(Math.max(O[i],O[i+1],O[i+2])>110)pts.push([x,y])}
function err(b,s,dx,dy){let e=0;for(const [x,y] of pts){const X=(x-1024)*s+1024+dx,Y=(y-1024)*s+1024+dy;for(let c=0;c<3;c++)e+=Math.abs(smp(b,X,Y,c)-O[(y*W+x)*3+c]);}return e/pts.length/3}
function fit(b,bx){ // initial from bbox
 let s=(bx[2]-bx[0])/(bo[2]-bo[0]), s2=(bx[3]-bx[1])/(bo[3]-bo[1]);
 let sc=(s+s2)/2, dx=(bx[0]+bx[2])/2-((bo[0]+bo[2])/2-1024)*sc-1024, dy=(bx[1]+bx[3])/2-((bo[1]+bo[3])/2-1024)*sc-1024;
 let best=[err(b,sc,dx,dy),sc,dx,dy];
 for(const step of [[0.004,4],[0.002,2],[0.001,1],[0.0005,0.5],[0.00025,0.25]]){let improved=true;while(improved){improved=false;for(const [ds,ddx,ddy] of [[1,0,0],[-1,0,0],[0,1,0],[0,-1,0],[0,0,1],[0,0,-1]]){const c=[best[1]+ds*step[0],best[2]+ddx*step[1],best[3]+ddy*step[1]];const e=err(b,...c);if(e<best[0]){best=[e,...c];improved=true}}}}
 return {sx:s,sy:s2,err:best[0],s:best[1],dx:best[2],dy:best[3]};
}
const fa=fit(A,ba), fb=fit(B,bb);console.log('fit A',fa,'\nfit B',fb, '\nidentity err A',err(A,1,0,0),'B',err(B,1,0,0));
fs.writeFileSync('fit.json',JSON.stringify({fa,fb,bo}));
