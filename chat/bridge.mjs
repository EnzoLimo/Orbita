// orbita-host-v1
// orbita-reuse-v1
import {createChatGPT,CHATGPT_USAGE_URL} from './dist/index.js';
import {spawnSync} from 'node:child_process';
import {join} from 'node:path';
import {readFileSync,readSync,writeSync,read} from 'node:fs';

// Synchronous SDK callbacks. Only the parent app owns the anonymous pipes.
const hosted=process.argv[2]==='--host-v1';
function readBytes(size){
  if(size<1||size>128*1024*1024)throw new Error('frame');
  const data=Buffer.allocUnsafe(size);
  for(let pos=0;pos<size;){
    const n=readSync(0,data,pos,size-pos,null);
    if(!n)throw new Error('eof');
    pos+=n;
  }
  return data;
}
const frame=()=>readBytes(readBytes(4).readUInt32LE());

// Keep the event loop available for socket close and keep-alive while idle.
async function nextFrame(){
  const header=Buffer.alloc(4);
  for(let pos=0;pos<4;){
    const n=await new Promise((resolve,reject)=>read(0,header,pos,4-pos,null,
      (error,count)=>error?reject(error):resolve(count)));
    if(!n)return null;
    pos+=n;
  }
  return readBytes(header.readUInt32LE());
}

const send=value=>process.stdout.write(JSON.stringify(value)+'\n');
const run=(command,input)=>{
  const p=spawnSync(join(process.env.SystemRoot,'System32','WindowsPowerShell','v1.0','powershell.exe'),
    ['-NoProfile','-NonInteractive','-Command',command],{input,encoding:'utf8',windowsHide:true,timeout:15000});
  if(p.status!==0)throw new Error('windows');
  return p.stdout.trim();
};
function protect(op,data){
  if(hosted){
    const request=Buffer.from(JSON.stringify({dpapi:op,data:Buffer.from(data).toString('base64')})+'\n');
    for(let pos=0;pos<request.length;)pos+=writeSync(1,request,pos,request.length-pos);
    return frame();
  }
  const result=run('Add-Type -AssemblyName System.Security; $ErrorActionPreference="Stop"; $b=[Convert]::FromBase64String([Console]::In.ReadToEnd()); [Console]::Write([Convert]::ToBase64String([Security.Cryptography.ProtectedData]::'+op+'($b,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)))',Buffer.from(data).toString('base64'));
  if(!result)throw new Error('dpapi');
  return Buffer.from(result,'base64');
}
const credentialEncryption={id:'windows-dpapi-user',isAvailable:()=>process.platform==='win32',encrypt:v=>protect('Protect',v),decrypt:v=>protect('Unprotect',v).toString('utf8')};
async function main(q){
 const client=createChatGPT({appName:'Órbita',appId:'orbita.desktop',redirectPort:0,sendHostId:true,
 storageDir:join(process.env.ORBITA_DATA_ROOT,'auth'),credentialEncryption,
 openBrowser:async url=>{
   if(new URL(url).origin!=='https://auth.openai.com')throw new Error('origin');
   run('$url=[Console]::In.ReadToEnd(); Start-Process -FilePath $url',url);
 }});
  if(q.op==='test'){send({ok:credentialEncryption.decrypt(credentialEncryption.encrypt('voz 123'))==='voz 123'});return;}
  if(q.op==='login')await client.signIn(q.id?{profileId:q.id}:{});
  if(q.op==='add')await client.signIn({newProfile:true});
  if(q.op==='select')await client.selectProfile(q.id);
  if(q.op==='logout')await client.disconnect();
  const state=await client.getSession();
  if(q.op==='ask'||q.op==='models'){
    if(state.status!=='connected'||!state.sharing||state.profileId!==q.id){send({error:'session'});return;}
    // The panel already resolved explicit models against the signed-in account.
    const models=q.op==='ask'&&q.model?[{slug:q.model}]:await client.listModels();
    if(q.op==='models'){send({models:models.map(m=>m.slug)});return;}
    const choices=q.model?[q.model]:['gpt-6.1-terra','gpt-6.2-sol','gpt-5.4-mini',...models.map(m=>m.slug)];
    const model=choices.find(name=>models.some(m=>m.slug===name));
    if(!model){send({error:'model'});return;}
    const effort=['low','medium','high'].includes(q.effort)?q.effort:'low';
    const result=await client.streamResponse({model,effort,instructions:q.instructions,input:q.input,picture:q.picture,schema:q.schema,onDelta:delta=>send({delta})});
    send({text:result.text,model});
    return;
  }
  const profiles=await client.listProfiles();
  send({connected:state.status==='connected'&&state.sharing,id:state.profileId??'',profiles:profiles.map(p=>({id:p.id,label:p.identity?.email||p.label,status:p.status})),usage:CHATGPT_USAGE_URL});
}
try{
  if(hosted&&process.argv[3]==='--reuse'){
    for(;;){
      const bytes=await nextFrame();
      if(!bytes)break;
      const q=JSON.parse(bytes.toString('utf8'));
      bytes.fill(0);
      await main(q);
      if(q.op!=='models'&&q.op!=='ask')break;
    }
  }else await main(JSON.parse(hosted?frame().toString('utf8'):readFileSync(0,'utf8')));
}
catch(e){send({error:String(e.code||e.status||'failed').replace(/[^a-z0-9_-]/gi,'').slice(0,60)});process.exitCode=1;}

