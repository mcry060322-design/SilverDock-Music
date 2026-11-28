(() => {
  const progress = document.querySelector('[aria-label="播放进度调节"]');
  if (!progress) return {ok:false};
  let panel = progress;
  while (panel.parentElement && !panel.querySelector('.main-title')) panel = panel.parentElement;
  const firstText = root => root ? [...root.querySelectorAll('*')].filter(x => !x.children.length).map(x => x.textContent.trim()).find(Boolean) || root.textContent.trim() : '';
  const title = firstText(panel.querySelector('.main-title'));
  const artist = (panel.querySelector('.author')?.textContent || '').trim();
  const times = [...progress.querySelectorAll('*')].map(x => !x.children.length && x.textContent.match(/(\d+):(\d{2})\s*\/\s*(\d+):(\d{2})/)).find(Boolean);
  let duration = times ? Number(times[3])*60+Number(times[4]) : 0;
  let position = times ? Number(times[1])*60+Number(times[2]) : 0;
  const clock=position;
  let percentage = Number.parseFloat(progress.style.getPropertyValue('--track-precent'));
  if (!Number.isFinite(percentage)) {
    const fill = progress.querySelector('.track');
    const width = progress.getBoundingClientRect().width;
    if (fill && width > 0) percentage = fill.getBoundingClientRect().width/width*100;
  }
  if (duration > 0 && Number.isFinite(percentage)) position = Math.max(0,Math.min(1,percentage/100))*duration;
  return {ok:!!title,title,artist,duration,position,clock,playing:!!panel.querySelector('[aria-label="pause"]')};
})()
