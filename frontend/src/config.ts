export const config = {
  apiBase: import.meta.env.VITE_API_BASE ?? '',
  clientId: import.meta.env.VITE_AZURE_CLIENT_ID || '376395d7-6644-49d2-976a-4fe827b979d4',
  tenantId: import.meta.env.VITE_AZURE_TENANT_ID || 'common',
  scopes: ['openid', 'profile', 'email', 'User.Read'],
}
