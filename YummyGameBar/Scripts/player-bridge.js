(() => {
  'use strict';
  const token = __HOST_TOKEN__;
  const marker = 'yummy-overlay-player-v1';
  const allowedHost = host => /(^|\.)(yammyanime\.club|yummyanime\.club|ceramet\.net)$/.test(host) ||
    /(^|\.)kodik(player)?\.(com|info|biz|cc)$/.test(host);
  if (!allowedHost(location.hostname) || window.__yummyPlayerBridge) return;
  const id = (crypto.randomUUID?.() || String(Date.now()) + Math.random());
  let last = '';
  const text = e => (e?.textContent || '').trim().slice(0, 120);
  const visibleFrame = child => {
    const frame = [...document.querySelectorAll('iframe')].find(e => e.contentWindow === child);
    if (!frame) return false;
    const rect = frame.getBoundingClientRect();
    return rect.width > 0 && rect.height > 0 && getComputedStyle(frame).visibility !== 'hidden';
  };
  function emit(state) {
    const message = { marker, token, state };
    if (window === top) window.chrome?.webview?.postMessage(message);
    else parent.postMessage(message, '*');
  }
  function options(selector) {
    const select = document.querySelector(selector);
    return select ? [...select.options].slice(0, 200).map(o => ({value:o.value, label:o.text.slice(0,120), selected:o.selected})) : [];
  }
  function customOptions(selector) {
    return [...document.querySelectorAll(selector)].slice(0,200).map(e => ({
      value:e.getAttribute('data-value') || '', label:text(e),
      selected:e.classList.contains('ultimateSelect_option__isSelected')
    }));
  }
  function report(force = false) {
    const parlorate = !!document.querySelector('.voiceSelect .ultimateSelect_option');
    const kodik = !!document.querySelector('.serial-translations-box select');
    if (!parlorate && !kodik) return;
    const state = {
      id, host:location.hostname, player:parlorate ? 'Parlorate' : 'Kodik',
      voices:parlorate ? customOptions('.voiceSelect .ultimateSelect_option') : options('.serial-translations-box select'),
      episodes:parlorate ? customOptions('.episodeSelect .ultimateSelect_option') : options('.serial-series-box select'),
      seasons:kodik ? options('.serial-seasons-box select') : []
    };
    const signature = JSON.stringify(state);
    if (force || signature !== last) { last = signature; emit(state); }
  }
  function selectNative(selector, value) {
    const select = document.querySelector(selector);
    if (!select || ![...select.options].some(o=>o.value === value)) return;
    select.value = value;
    select.dispatchEvent(new Event('change', {bubbles:true}));
  }
  function selectCustom(selector, value) {
    const element = [...document.querySelectorAll(selector)].find(e=>e.getAttribute('data-value') === value);
    element?.click();
  }
  function command(data) {
    if (!data || data.token !== token) return;
    if (data.target === id || data.target === '*') {
      const value = String(data.value ?? '');
      if (data.action === 'voice') {
        selectCustom('.voiceSelect .ultimateSelect_option', value);
        selectNative('.serial-translations-box select', value);
      } else if (data.action === 'episode') {
        selectCustom('.episodeSelect .ultimateSelect_option', value);
        selectNative('.serial-series-box select', value);
      } else if (data.action === 'season') {
        selectNative('.serial-seasons-box select', value);
      } else if (data.action === 'quality' || data.action === 'settings') {
        for (const player of document.querySelectorAll('.video-js')) {
          player.classList.remove('vjs-user-inactive');
          player.classList.add('vjs-user-active');
        }
        const gear = document.querySelector('.videoConfig_button');
        if (gear) {
          const menu = document.querySelector('.videoConfig_settings');
          if (!menu || getComputedStyle(menu).display === 'none' || getComputedStyle(menu).visibility === 'hidden' || Number(getComputedStyle(menu).opacity) === 0 || menu.getBoundingClientRect().height === 0) gear.click();
          if (data.action === 'quality') document.querySelector('.configMenu[title="Select quality"]')?.click();
        } else {
          document.querySelector('.player_settings, .settings-button, .vjs-settings-button')?.click();
        }
      } else if (['volume','rate','pause'].includes(data.action)) {
        for (const video of document.querySelectorAll('video')) {
          // Ignore the small separate advertisement video elements.
          if (video.classList.contains('v-player__video-vast') || video.classList.contains('v-player__video-vpaid')) continue;
          if (data.action === 'volume' && Number.isFinite(+value)) video.volume = Math.max(0,Math.min(1,+value));
          if (data.action === 'rate' && Number.isFinite(+value)) video.playbackRate = Math.max(0.25,Math.min(3,+value));
          if (data.action === 'pause') video.pause();
        }
      }
      report(true);
    }
    for (const frame of document.querySelectorAll('iframe')) {
      if (visibleFrame(frame.contentWindow)) frame.contentWindow.postMessage({marker,token,command:data}, '*');
    }
  }
  addEventListener('message', event => {
    const data = event.data;
    if (!data || data.marker !== marker || data.token !== token) return;
    if (data.command && event.source === parent && window !== top) command(data.command);
    else if (data.state && allowedHost(data.state.host || '') && visibleFrame(event.source)) emit(data.state);
  });
  window.__yummyPlayerBridge = { command };
  // Only the top document receives native commands; messages relay into visible children.
  setInterval(() => report(true), 1500);
  addEventListener('DOMContentLoaded', () => report(true));
})();
