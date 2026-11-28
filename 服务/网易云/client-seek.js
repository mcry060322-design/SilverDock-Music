async function(request) {
  const progress=document.querySelector('[aria-label="播放进度调节"]');
  const input=progress?.querySelector('input[type="range"]');
  if(!input)return {ok:false,error:'找不到网易云进度控件'};
  let panel=progress;
  while(panel.parentElement&&!panel.querySelector('.main-title'))panel=panel.parentElement;
  const titleRoot=panel.querySelector('.main-title');
  const title=titleRoot?[...titleRoot.querySelectorAll('*')].filter(x=>!x.children.length).map(x=>x.textContent.trim()).find(Boolean)||titleRoot.textContent.trim():'';
  const duration=Number(input.max);
  if(request.probe!==true&&(title!==request.title||Math.abs(duration-request.duration)>1))return {ok:false,error:'歌曲已切换，请重新调整进度'};
  let fiber=progress[Object.keys(progress).find(k=>k.startsWith('__reactInternalInstance')||k.startsWith('__reactFiber'))];
  let change=null,end=null;
  for(let i=0;fiber&&i<12;i++,fiber=fiber.return){
    for(let hook=fiber.memoizedState,j=0;hook&&j<100;j++,hook=hook.next){
      const value=hook.memoizedState;
      if(!Array.isArray(value)||typeof value[0]!=='function')continue;
      const source=String(value[0]);
      if(source.includes('inSeek:!0')&&source.includes('time:'))change=value[0];
      if(source.includes('playing/setPlayingPosition'))end=value[0];
    }
    if(change&&end)break;
  }
  if(!change||!end)return {ok:false,error:'此版本网易云暂不支持组件跳转'};
  if(request.probe===true)return {ok:true,title,duration,position:Number(input.value)};
  const seconds=Math.max(0,Math.min(duration-.1,Number(request.seconds)));
  if(!Number.isFinite(seconds))return {ok:false,error:'进度无效'};
  // Use the client's own change/commit callbacks, including its trial restrictions.
  change(seconds);
  await end(seconds);
  return {ok:true,seconds,title};
}
