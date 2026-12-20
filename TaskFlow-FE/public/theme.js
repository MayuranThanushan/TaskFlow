// Runs before the app so the chosen theme is applied before first paint. Kept as an external file: the content security policy blocks inline scripts.
(function () {
  var choice = null
  try { choice = localStorage.getItem('taskflow.theme') } catch { /* Storage can be blocked; follow the device. */ }
  if (choice === 'light' || choice === 'dark') document.documentElement.setAttribute('data-theme', choice)
})()
