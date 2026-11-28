'use strict';
// One request per child process. No listening port; credentials travel only via stdin.
const fs = require('fs');
const path = require('path');
const temp = path.join(process.env.LOCALAPPDATA || require('os').tmpdir(), 'SilverDock-Music', 'Data', '音乐临时');
fs.mkdirSync(temp, {recursive:true});
process.env.TEMP = temp; process.env.TMP = temp;
for (const key of ['HTTP_PROXY','HTTPS_PROXY','ALL_PROXY','http_proxy','https_proxy','all_proxy']) delete process.env[key];
process.env.NO_PROXY = process.env.no_proxy = '*';
console.log = console.warn = console.error = () => {};
require('node:dns').setDefaultResultOrder('ipv4first');
// The bundled PC endpoint fails TLS on this network; use NetEase's working endpoint.
require('NeteaseCloudMusicApi/util/config.json').APP_CONF.eapiDomain = 'https://interface3.music.163.com';
const api = require('NeteaseCloudMusicApi');

// A valid song URL can point at a CDN that never delivers audio on this network.
function checkAudio(url,redirects=0,deadline=Date.now()+4500) {
  return new Promise((resolve,reject)=>{
    const protocol=new URL(url).protocol;
    if(!['https:','http:'].includes(protocol)||Date.now()>=deadline){
      reject(new Error('音频地址不可用'));return;
    }
    const transport=protocol==='https:'?require('https'):require('http');
    const request=transport.get(url,{headers:{Range:'bytes=0-4095'}},response=>{
      const location=response.headers.location;
      if(location&&[301,302,303,307,308].includes(response.statusCode)&&redirects<3){
        response.destroy();
        try{resolve(checkAudio(new URL(location,url).href,redirects+1,deadline));}catch(error){reject(error);}
        return;
      }
      const type=String(response.headers['content-type']||'').split(';')[0].trim().toLowerCase();
      if(![200,206].includes(response.statusCode)||!(type.startsWith('audio/')||['application/octet-stream','application/mp4','video/mp4'].includes(type))){
        reject(new Error('音乐服务器未返回音频'));
        response.destroy();
        return;
      }
      response.once('data',()=>{
        resolve();
        response.destroy();
      });
      response.once('end',()=>reject(new Error('音乐服务器返回了空音频')));
      response.once('error',reject);
      response.once('aborted',()=>reject(new Error('音频连接已中断')));
    });
    const timer=setTimeout(()=>request.destroy(new Error('音频连接超时')),Math.max(1,deadline-Date.now()));
    request.once('error',reject);
    request.once('close',()=>clearTimeout(timer));
  });
}

let finished=false;
const finish = value => {if(finished)return;finished=true;process.stdout.write(JSON.stringify(value),()=>process.exit(0));};
const timeout = setTimeout(() => finish({ok:false,error:'网易云请求超时，请稍后重试'}), 28000);
let input='';
process.stdin.setEncoding('utf8');
process.stdin.on('data', chunk => {input+=chunk;if(input.length>1048576)finish({ok:false,error:'请求过长'});});
process.stdin.on('end', async () => {
  try {
    const request=JSON.parse(input), payload=request.payload||{}, cookie=request.cookie||'';
    const call=async (name, query={}) => {
      let result;
      try {result=await api[name]({...query,cookie,proxy:''});}
      catch(thrown) {
        const body=(thrown&&thrown.body)||{};
        const message=String((thrown&&thrown.message)||body.message||body.msg||'');
        const error=new Error(message||'网易云暂时无法连接');
        error.risk=/网络环境存在风险/.test(message)||Number(body.code)===400||Number(thrown&&thrown.status)===400;
        throw error;
      }
      const body=result.body||{};
      if(body.code && body.code!==200) {
        const message=String(body.message||body.msg||'');
        const error=new Error(body.code===301?'请重新扫码连接网易云':(message||('网易云未返回可用内容（'+body.code+'）')));
        error.risk=/网络环境存在风险/.test(message)||body.code===400;
        throw error;
      }
      return body;
    };
    // Plain music.163.com endpoints: the eapi channel is rejected by NetEase risk control on
    // some networks/accounts, while these public endpoints keep working with the same cookie.
    const UA='Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36';
    const httpsGet=(pathname,query)=>new Promise((resolve,reject)=>{
      const qs=Object.keys(query||{}).map(key=>key+'='+encodeURIComponent(query[key])).join('&');
      const request=require('https').request({host:'music.163.com',path:pathname+(qs?'?'+qs:''),method:'GET',headers:{'User-Agent':UA,'Referer':'https://music.163.com/','Cookie':cookie||''}},response=>{
        const chunks=[];response.on('data',chunk=>chunks.push(chunk));
        response.on('end',()=>{try{resolve(JSON.parse(Buffer.concat(chunks).toString('utf8')));}catch(error){reject(new Error('网易云返回内容无法解析'));}});
      });
      request.on('error',reject);
      request.setTimeout(15000,()=>request.destroy(new Error('网易云请求超时')));
      request.end();
    });
    const plainLyric=async id=>{
      try {
        const body=await httpsGet('/api/song/lyric',{id:String(id),lv:'1',kv:'1',tv:'-1'});
        return String(((body||{}).lrc||{}).lyric||'');
      } catch(error) {return '';}
    };
    const plainTrack=async id=>{
      const [streams,details,lyric]=await Promise.all([
        httpsGet('/api/song/enhance/player/url',{ids:'['+id+']',br:'320000'}),
        httpsGet('/api/song/detail',{ids:'['+id+']'}),payload.deferLyrics?'':plainLyric(id)
      ]);
      const stream=(streams.data||[])[0];
      if(!stream||!stream.url||stream.freeTrialInfo)throw new Error('该歌曲暂不能完整播放');
      const song=(details.songs||[])[0];
      if(!song)throw new Error('没有查到这首歌');
      return {ok:true,id:String(id),title:song.name,artist:(song.artists||[]).map(x=>x.name).join(' / '),url:stream.url,lyric,duration:Number(song.duration||0)/1000};
    };
    const plainMeta=async id=>{
      const song=((await httpsGet('/api/song/detail',{ids:'['+id+']'})).songs||[])[0];
      if(!song)throw new Error('没有查到这首歌');
      return {ok:true,id:String(song.id),title:song.name,artist:(song.artists||[]).map(x=>x.name).join(' / '),duration:Number(song.duration||0)/1000,lyric:await plainLyric(song.id)};
    };
    if(request.op==='selftest') return finish({ok:true,version:require('NeteaseCloudMusicApi/package.json').version});
    if(request.op==='networkcheck') {
      const id='28095742';
      try {
        const words=await call('lyric',{id});
        const streams=(await call('song_url_v1',{id,level:'standard'})).data||[];
        const stream=streams.find(x=>x.url&&!x.freeTrialInfo);
        if(!stream)throw new Error('测试歌曲未返回可完整播放地址');
        return finish({ok:true,id,url:stream.url,lyricLength:((words.lrc&&words.lrc.lyric)||'').length,channel:'eapi'});
      } catch(error) {
        if(!error.risk)throw error;
        const probe=await plainMeta('209015');
        return finish({ok:true,id:probe.id,url:'',lyricLength:(probe.lyric||'').length,channel:'plain'});
      }
    }
    if(request.op==='qr') {
      const key=(await call('login_qr_key')).data.unikey;
      const image=(await call('login_qr_create',{key,qrimg:true})).data.qrimg;
      return finish({ok:true,key,image});
    }
    if(request.op==='check') {
      const result=await api.login_qr_check({key:payload.key});
      return finish({ok:true,code:result.body.code,cookie:result.body.code===803?result.body.cookie:''});
    }
    if(request.op==='meta') {
      const song=(await call('song_detail',{ids:String(payload.id)})).songs[0];
      if(!song)throw new Error('没有查到这首歌');
      let lyric='';try {lyric=(await call('lyric',{id:String(song.id)})).lrc.lyric||'';}catch{}
      return finish({ok:true,id:String(song.id),title:song.name,artist:(song.ar||song.artists||[]).map(x=>x.name).join(' / '),duration:Number(song.dt||0)/1000,lyric});
    }
    const matchSong=async () => {
      const normalize=value=>String(value||'').normalize('NFKC').toLowerCase().replace(/[\s\p{P}\p{S}]/gu,'');
      const title=normalize(payload.title), artist=normalize(payload.artist), duration=Number(payload.duration)||0;
      if(!title||!artist)throw new Error('缺少歌曲名称或歌手');
      const found=await call('cloudsearch',{keywords:payload.title+' '+payload.artist,type:1,limit:12});
      const choices=((found.result&&found.result.songs)||[]).filter(song=>normalize(song.name)===title).map(song=>{
        const authors=(song.ar||song.artists||[]).map(x=>normalize(x.name));
        const author=authors.some(x=>x===artist||artist.includes(x)||x.includes(artist));
        const delta=Math.abs(Number(song.dt||song.duration||0)/1000-duration);
        return {song,author,delta};
      }).filter(x=>x.author&&(!duration||x.delta<=4)).sort((a,b)=>a.delta-b.delta);
      return choices[0]?.song;
    };
    if(request.op==='theme') {
      let id=String(payload.id||'');
      if(!/^\d{1,20}$/.test(id)) id=String((await matchSong())?.id||'');
      if(!id)return finish({ok:true,genres:'',tags:''});
      const summary=await call('song_wiki_summary',{id});
      const genres=[], tags=[];
      for(const block of summary.data?.blocks||[]) {
        for(const creative of block.creatives||[]) {
          const heading=creative.uiElement?.mainTitle?.title||'';
          const list=heading.includes('曲风')?genres:tags;
          for(const resource of creative.resources||[]) {
            const label=resource.uiElement?.mainTitle?.title;
            if(resource.resourceType==='melody_style' && label)list.push(label);
          }
        }
      }
      return finish({ok:true,genres:genres.join(' / '),tags:tags.join(' / ')});
    }
    if(request.op==='lyrics') {
      if(/^\d{1,20}$/.test(String(payload.id||''))) {
        const id=String(payload.id);
        try {
          const words=await call('lyric',{id});
          return finish({ok:true,id,lyric:words.lrc?.lyric||'',instrumental:!!words.nolyric});
        } catch(error) {
          if(!error.risk)throw error;
          return finish({ok:true,id,lyric:await plainLyric(id)});
        }
      }
      const song=await matchSong();
      if(!song)throw new Error('没有找到与当前版本匹配的歌词');
      const words=await call('lyric',{id:String(song.id)});
      return finish({ok:true,id:String(song.id),lyric:(words.lrc&&words.lrc.lyric)||'',translation:(words.tlyric&&words.tlyric.lyric)||'',instrumental:!!words.nolyric});
    }
    if(!cookie) throw new Error('请先在设置中扫码连接网易云');
    const profile=async () => {
      const result=await call('login_status');
      const account=result.data&&result.data.profile;
      if(!account || !account.userId)throw new Error('登录已失效，请重新扫码连接');
      return account;
    };
    if(request.op==='profile') {const account=await profile();return finish({ok:true,name:account.nickname});}
    const trackEapi=async id => {
      const [stream,details,words]=await Promise.all([
        call('song_url_v1',{id:String(id),level:'standard'}),
        call('song_detail',{ids:String(id)}),
        payload.deferLyrics?null:call('lyric',{id:String(id)}).catch(()=>null)
      ]);
      const urlInfo=stream.data[0];
      if(!urlInfo || !urlInfo.url || urlInfo.freeTrialInfo)throw new Error('该歌曲暂不能完整播放');
      const song=details.songs[0];
      const lyric=words?.lrc?.lyric||'';
      return {ok:true,id:String(id),title:song.name,artist:(song.ar||song.artists||[]).map(x=>x.name).join(' / '),url:urlInfo.url,lyric};
    };
    const track=async id => {
      try {return await trackEapi(id);}
      catch(error) {if(!error.risk)throw error;return await plainTrack(id);}
    };
    if(request.op==='track') {
      try{return finish(await track(payload.id));}
      catch(error){if(!error.risk)throw error;return finish(await plainTrack(payload.id));}
    }
    if(request.op==='random') {
      const source=payload.source==='liked'?'liked':'recommend';
      const cacheFile=path.join(temp,'candidates-'+source+'.json');
      const accountKey=require('crypto').createHash('sha256').update(cookie).digest('hex');
      const reuse=Array.isArray(payload.candidates)&&payload.candidates.length>0;
      let ids=reuse?payload.candidates.filter(id=>/^\d+$/.test(id)):null;
      if(!ids?.length){
        try {
          const saved=JSON.parse(fs.readFileSync(cacheFile,'utf8'));
          const age=Date.now()-saved.time;
          if(saved.accountKey===accountKey&&age>=0&&age<900000&&new Date(saved.time).toDateString()===new Date().toDateString()&&Array.isArray(saved.ids))
            ids=saved.ids.filter(id=>/^\d{1,20}$/.test(id));
        } catch {}
      }
      const fresh=!ids?.length;
      if(fresh&&source==='liked') {
        const account=await profile();
        try {ids=(await call('likelist',{uid:account.userId})).ids?.map(String);}
        catch { /* Older accounts may only expose the collection as a playlist. */ }
        if(!ids?.length){
          let lists=null;
          try{lists=(await call('user_playlist',{uid:account.userId,limit:100})).playlist||[];}
          catch(error){if(!error.risk)throw error;}
          if(!lists)lists=(await httpsGet('/api/user/playlist',{uid:String(account.userId),limit:'100'})).playlist||[];
          const own=lists.filter(x=>x.creator&&Number(x.creator.userId)===Number(account.userId));
          const liked=own.find(x=>x.specialType===5)||own.find(x=>x.name&&x.name.endsWith('喜欢的音乐'));
          if(!liked)throw new Error('没有找到我喜欢的音乐歌单');
          let trackIds=null;
          try{trackIds=(await call('playlist_detail',{id:liked.id})).playlist.trackIds||[];}
          catch(error){if(!error.risk)throw error;}
          if(!trackIds)trackIds=((await httpsGet('/api/playlist/detail',{id:String(liked.id)})).playlist||{}).trackIds||[];
          ids=trackIds.map(x=>String(x.id));
        }
      } else if(fresh) {
        let body=null;
        try{body=await call('recommend_songs');}
        catch(error){if(!error.risk)throw error;}
        if(!body)body=await httpsGet('/api/v3/discovery/recommend/songs',{limit:'50'});
        ids=((body.data&&body.data.dailySongs)||body.recommend||[]).map(x=>String(x.id));
      }
      const candidates=Array.from(new Set(ids));
      if(fresh&&candidates.length){
        const draft=cacheFile+'.'+process.pid+'.tmp';
        try {
          fs.writeFileSync(draft,JSON.stringify({accountKey,time:Date.now(),ids:candidates}));
          fs.renameSync(draft,cacheFile);
        } catch {try{fs.unlinkSync(draft);}catch{}}
      }
      ids=candidates.filter(id=>id!==String(payload.exclude||''));
      if(!ids.length)throw new Error('这个来源暂时没有可播放歌曲');
      // Look up a shuffled sample in one request so slow CDNs do not spend the
      // entire startup deadline on a series of individual metadata lookups.
      const picks=[];
      while(ids.length&&picks.length<30)picks.push(ids.splice(require('crypto').randomInt(ids.length),1)[0]);
      const joined=picks.join(',');
      let streams,details;
      try{
        [streams,details]=await Promise.all([
          call('song_url_v1',{id:joined,level:'standard'}),call('song_detail',{ids:joined})
        ]);
      }catch(error){
        if(!error.risk)throw error;
        [streams,details]=await Promise.all([
          httpsGet('/api/song/enhance/player/url',{ids:'['+joined+']',br:'320000'}),
          httpsGet('/api/song/detail',{ids:'['+joined+']'})
        ]);
      }
      const songs=new Map((details.songs||[]).map(song=>[String(song.id),song]));
      const audio=new Map((streams.data||[]).filter(item=>item.url&&!item.freeTrialInfo)
        .map(item=>[String(item.id),item.url]));
      const hosts=new Set(),firstByHost=[],remaining=[];
      for(const id of picks){
        if(!songs.has(id)||!audio.has(id))continue;
        const host=new URL(audio.get(id)).host;
        (hosts.has(host)?remaining:firstByHost).push(id);
        hosts.add(host);
      }
      const queue=firstByHost.concat(remaining);
      if(!queue.length)throw new Error('这个来源暂时没有可完整播放的歌曲');
      let selected=false;
      const tryNext=async()=>{
        while(!selected&&queue.length){
          const id=queue.shift();
          try{await checkAudio(audio.get(id));}catch{continue;}
          selected=true;
          return id;
        }
        throw new Error('已取得歌单，但音频服务器暂时无法连接，请再点播放重试');
      };
      let id;
      try{id=await Promise.any(Array.from({length:Math.min(3,queue.length)},tryNext));}
      catch(error){throw error.errors[0];}
      const song=songs.get(id);
      const result={ok:true,id,title:song.name,artist:(song.ar||song.artists||[]).map(x=>x.name).join(' / '),
        url:audio.get(id),duration:Number(song.dt||song.duration||0)/1000,lyric:payload.deferLyrics?'':await plainLyric(id)};
      if(!reuse)result.candidates=candidates;
      return finish(result);
    }
    throw new Error('未知音乐操作');
  } catch(error) {const body=error&&error.body;finish({ok:false,error:error&&error.message?error.message:body&&(body.message||body.msg)?String(body.message||body.msg):'网易云暂时无法连接',status:error&&error.status?error.status:0});}
  finally {clearTimeout(timeout);}
});
