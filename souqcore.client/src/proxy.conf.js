const { env } = require('process');

const rawUrl = env.ASPNETCORE_HTTPS_PORT
  ? `https://localhost:${env.ASPNETCORE_HTTPS_PORT}`
  : env.ASPNETCORE_URLS
    ? env.ASPNETCORE_URLS.split(';')[0]
    : 'http://localhost:5265';

const target = rawUrl.replace('://0.0.0.0:', '://localhost:');

const PROXY_CONFIG = [
  {
    context: [
      "/api",
      "/uploads"
    ],
    target,
    secure: false
  },
  {
    context: [
      "/hubs"
    ],
    target,
    secure: false,
    ws: true
  }
];

module.exports = PROXY_CONFIG;
