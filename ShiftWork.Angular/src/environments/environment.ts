// The API answers at the same address as the web: `ng serve` passes /api on (proxy.conf.json), and in production nginx does.
export const environment = {
  production: false,
  googleAnalyticsId: 'G-7X3Z5F6Y7Z',
  apiUrl: '/api',
  mcpUrl: process.env.MCP_URL || 'http://localhost:8080',
  // Kiosk auto-refresh interval for employee status (milliseconds)
  kioskStatusRefreshMs: 45000,
};
