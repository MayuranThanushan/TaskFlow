import { useEffect, useState } from 'react'
import type { ApiClient } from '../../api/client'
import { planningEnabled } from '../flags'
import type { ProjectPlan, TaskPlanSummary } from './types'
type Plan = { key: string; plan?: ProjectPlan; tasks: Map<string, TaskPlanSummary>; failed: boolean }
/** Optional decoration for a board or list. The page works without it, so a failure is shown as a hint and never blocks work. */
export function useProjectPlan(client: ApiClient, projectId: string, revision: unknown = 0) {
  const enabled = planningEnabled() && client.resourceKey.startsWith('workspace:')
  const key = client.resourceKey + ':' + projectId
  const [state, setState] = useState<Plan>({ key, tasks: new Map(), failed: false })
  useEffect(() => {
    if (!enabled) return
    const controller = new AbortController(), path = '/projects/' + encodeURIComponent(projectId) + '/planning'
    void Promise.all([client.request<ProjectPlan>({ url: path, signal: controller.signal }), client.request<{ items: TaskPlanSummary[] }>({ url: path + '/tasks', signal: controller.signal })])
      .then(([plan, tasks]) => { if (!controller.signal.aborted) setState({ key, plan, tasks: new Map(tasks.items.map(item => [item.taskId, item])), failed: false }) })
      .catch(() => { if (!controller.signal.aborted) setState({ key, tasks: new Map(), failed: true }) })
    return () => controller.abort()
  }, [client, projectId, key, enabled, revision])
  return state.key === key ? state : { key, tasks: new Map<string, TaskPlanSummary>(), failed: false }
}
