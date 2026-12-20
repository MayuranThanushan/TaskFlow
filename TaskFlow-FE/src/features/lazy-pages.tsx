import { lazy, Suspense } from 'react'
import type { ComponentType } from 'react'
import type { ApiClient } from '../api/client'
import { LazyPanelBoundary } from '../components/LazyPanelBoundary'
import type { Company } from './companies/CompanyPages'

// Less common pages load on demand, so they do not slow the first visit down.
function page<T extends object>(title: string, load: () => Promise<ComponentType<T>>) {
  const Page = lazy(() => load().then(component => ({ default: component }))) as unknown as ComponentType<T>
  return function LazyPage(props: T) {
    return <LazyPanelBoundary headingLevel={1} title={title + ' could not load.'} message="Reload to get the current version of TaskFlow." reloadLabel={'Reload ' + title}><Suspense fallback={<section className="projects-page"><h1>{title}</h1><p role="status">Opening {title}...</p></section>}><Page {...props} /></Suspense></LazyPanelBoundary>
  }
}
export const ProjectCalendarPage = page<{ client: ApiClient }>('Calendar', () => import('./planning/ProjectCalendarPage').then(m => m.ProjectCalendarPage))
export const ProjectPlanningPage = page<{ client: ApiClient }>('Labels & milestones', () => import('./planning/ProjectPlanningPage').then(m => m.ProjectPlanningPage))
export const CompanyPlanPage = page<{ client: ApiClient; company: Company }>('Plan & data', () => import('./platform/CompanyPlanPage').then(m => m.CompanyPlanPage))
export const DeveloperPage = page<{ client: ApiClient; company: Company }>('API & webhooks', () => import('./platform/DeveloperPage').then(m => m.DeveloperPage))
