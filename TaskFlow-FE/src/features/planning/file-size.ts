export function fileSize(bytes: number) {
  return bytes < 1024 ? bytes + ' B' : bytes < 1024 ** 2 ? Math.round(bytes / 1024) + ' KB' : bytes < 1024 ** 3 ? (bytes / 1024 ** 2).toFixed(1).replace('.0', '') + ' MB' : (bytes / 1024 ** 3).toFixed(1).replace('.0', '') + ' GB'
}
