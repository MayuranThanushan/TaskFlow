const on = (value: unknown) => value === 'true'
// Read when used so a build replaces them and tests can set them. The server checks its own gates as well.
export const planningEnabled = () => on(import.meta.env.VITE_PLANNING_ENABLED)
export const attachmentsEnabled = () => on(import.meta.env.VITE_ATTACHMENTS_ENABLED)
export const platformEnabled = () => on(import.meta.env.VITE_PLATFORM_ENABLED)
export const integrationsEnabled = () => on(import.meta.env.VITE_INTEGRATIONS_ENABLED)
