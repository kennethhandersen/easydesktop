// Runs the web version as a Cloudflare Worker. The files in public are served by Cloudflare itself; only /api comes here.
// The same helpers also work as Cloudflare Pages Functions, without this file.
import * as icon from './functions/api/icon.js';
import * as news from './functions/api/news.js';
import * as places from './functions/api/places.js';
import * as story from './functions/api/story.js';

const api = { '/api/icon': icon, '/api/news': news, '/api/places': places, '/api/story': story };

export default {
  fetch(request) {
    const found = api[new URL(request.url).pathname];
    if (!found) return new Response('Not found', { status: 404 });
    if (request.method !== 'GET') return new Response('Method not allowed', { status: 405, headers: { allow: 'GET' } });
    return found.onRequestGet({ request });
  }
};
