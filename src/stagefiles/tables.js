// which pacenote table of the game belongs to each stage, the road its distances are measured on, and where the finish calls are
// node tables.js <folder with .road and .stock files from pn.cs / st.cs> <game\stages> <game build>
const fs=require('fs'),zlib=require('zlib');const [,,IN,OUT,BUILD]=process.argv;const roads=new Map(),tab=[];
for(const f of fs.readdirSync(IN).filter(f=>f.endsWith('.road'))){const l=fs.readFileSync(IN+'/'+f,'utf8').trim().split('\n');const [v,t]=l[0].split('|');const p=l.slice(1).map(x=>x.split(' ').map(Number));
 const o=[];let last=null;p.forEach((q,i)=>{if(!last||q[3]-last[3]>=3.5||i==p.length-1){o.push(q[0]+' '+q[1]+' '+q[3]);last=q}});const body=o.join('\n');if(!roads.has(body))roads.set(body,roads.size);
 const st=fs.readFileSync(IN+'/'+v+'.stock','utf8').trim().split('\n').map(x=>x.split('|'));const fin=st.find(x=>x[1].split(' ').includes('Finish'));const stop=st.filter(x=>x[1].includes('StopAtMarshals')).pop();
 tab.push('T '+[v,t,roads.get(body),fin?fin[0]:0,stop?stop[0]:0].join('|'))}
fs.writeFileSync(OUT+'/tables.gz',zlib.gzipSync(['B '+BUILD,...[...roads.keys()].flatMap(b=>['R',b]),...tab].join('\n')+'\n',{level:9}));console.log(roads.size,'roads',tab.length,'stages',fs.statSync(OUT+'/tables.gz').size,tab.filter(t=>/\|0\|/.test(t.slice(t.indexOf('|',5)))).length,tab.filter(t=>/\|0$/.test(t)).length)
