// Local API records contain absolute URLs for eBay. Browser previews use the
// frontend proxy so the authenticated media cookie is sent on the same host.
export function mediaUrl(url: string): string {
  const onLocalhost = ['localhost', '127.0.0.1', '[::1]'].includes(window.location.hostname)
  if (!onLocalhost) return url
  return url.replace(/^https?:\/\/(?:localhost|127\.0\.0\.1|\[::1\]):5080(\/media\/)/i, '$1')
}
