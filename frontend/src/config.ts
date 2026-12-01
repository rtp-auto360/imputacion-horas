export const config = {
  apiBase: import.meta.env.VITE_API_BASE ?? '',
  clientId: import.meta.env.VITE_AZURE_CLIENT_ID || '9690d381-b489-4459-9a26-24205a60b7eb',
  tenantId: import.meta.env.VITE_AZURE_TENANT_ID || 'common',
  scopes: ['openid', 'profile', 'email', 'User.Read'],
}
