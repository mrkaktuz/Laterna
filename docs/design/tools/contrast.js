// Перевірка контрасту токенів: node contrast.js
const L=h=>{const c=[1,3,5].map(i=>parseInt(h.slice(i,i+2),16)/255).map(v=>v<=.03928?v/12.92:((v+.055)/1.055)**2.4);return .2126*c[0]+.7152*c[1]+.0722*c[2]};
const cr=(a,b)=>{const x=L(a),y=L(b);return (Math.max(x,y)+.05)/(Math.min(x,y)+.05)};
const T={
 light:{bg:'#F6F4F0',surface:'#FFFFFF',text:'#1E1C19',muted:'#625D55',accent:'#A8431A',onAccent:'#FFFFFF',danger:'#B3261E',ok:'#2B6B30',warn:'#7A5300',accentSoft:'#F8E7DE',dangerSoft:'#FBE9E7',warnSoft:'#FBF0D9'},
 dark:{bg:'#191816',surface:'#24221F',text:'#F2EFEA',muted:'#ABA59B',accent:'#F2915F',onAccent:'#1E1C19',danger:'#FF8A80',ok:'#86C98A',warn:'#E8B44A',accentSoft:'#3A2A21',dangerSoft:'#3B2321',warnSoft:'#352C19'}};
let fail=0;
for(const [n,t] of Object.entries(T)){
 const pairs=[['text','bg'],['text','surface'],['muted','bg'],['muted','surface'],['accent','surface'],['accent','bg'],['onAccent','accent'],['danger','surface'],['danger','dangerSoft'],['ok','surface'],['warn','surface'],['warn','warnSoft'],['text','accentSoft'],['accent','accentSoft']];
 for(const [f,b] of pairs){const r=cr(t[f],t[b]);if(r<4.5)fail++;console.log(n.padEnd(6),(f+' на '+b).padEnd(26),r.toFixed(2),r<4.5?'FAIL':'')}
}
process.exit(fail?1:0);
