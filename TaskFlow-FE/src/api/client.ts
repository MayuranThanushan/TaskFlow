import axios, { AxiosHeaders } from 'axios'
import type { AxiosAdapter, AxiosInstance, AxiosRequestConfig, RawAxiosHeaders } from 'axios'
import type { AccountCapabilities, AccountSecurity, AccountToken, AccountReset, Credentials, CsrfToken, FieldErrors, Profile, ProfileUpdate, Registration } from './types'

export class ApiError extends Error {
  readonly status?: number
  readonly fields: FieldErrors
  readonly code?: string

  constructor(message: string, status?: number, fields: FieldErrors = {}, code?: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.fields = fields
    this.code = code
  }
}

export function asApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error
  if (!axios.isAxiosError(error)) return new ApiError('Something went wrong. Please try again.')
  const status = error.response?.status
  const body: unknown = error.response?.data
  const fields: FieldErrors = {}
  if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
    for (const [key, value] of Object.entries(body.errors)) {
      if (Array.isArray(value) && value.every(item => typeof item === 'string')) fields[key] = value
    }
  }
  const code = body && typeof body === 'object' && 'code' in body && typeof body.code === 'string' ? body.code : undefined
  const message = code?.startsWith('board.') ? 'The board position changed or its ordering limit was reached. Reload the affected columns before choosing a new position.'
    : code === 'mfa.administration_required' ? 'Open Account security and confirm your identity with a fresh authenticator code before this company action.'
    : code === 'quota.exceeded' ? 'Pilot capacity reached. Contact your company owner or operations team.'
    : code === 'company.read_only' ? 'This company is read-only right now. Your work is safe and can still be read and exported. The company owner can see why in Plan & data.'
    : code === 'resource.conflict' ? 'This record changed. Your draft is kept. Compare the latest version before saving again.'
    : status === 428 ? 'Reload this record before making changes.'
    : status === 401 ? 'Email or password is incorrect, or the account is temporarily locked.'
    : status === 409 ? 'An account with this email already exists. Sign in to continue.'
      : status === 429 ? 'Too many attempts. Please wait a minute before trying again.'
        : status === 403 ? 'You do not have permission to do that.'
          : status === 400 ? 'Please check the details below and try again.'
            : status ? 'TaskFlow could not complete the request. Please try again.'
              : 'We could not reach TaskFlow. Check your connection and try again.'
  return new ApiError(message, status, fields, code)
}

export class ApiClient {
  private readonly transport: AxiosInstance
  private token?: string
  private pendingToken?: Promise<string>
  private tokenVersion = 0
  private identityVersion = 0
  private readonly unauthorized = new Set<() => void>()

  private controller = new AbortController()
  readonly resourceKey: string
  private readonly workspaceId?: string
  private readonly sessionClient?: ApiClient
  constructor(transport: AxiosInstance, workspaceId?: string, sessionClient?: ApiClient) {
    this.transport = transport
    this.workspaceId = workspaceId
    this.sessionClient = sessionClient
    this.resourceKey = workspaceId ? 'workspace:' + workspaceId : 'legacy'
  }

  forWorkspace(id: string) {
    if (!/^[1-9][0-9]*$/.test(id) || BigInt(id) > 9223372036854775807n) throw new ApiError('Invalid company.')
    return new ApiClient(this.transport, id, this.sessionClient ?? this)
  }

  cancelRequests() { this.controller.abort(); this.controller = new AbortController() }

  directory<T>(config: AxiosRequestConfig): Promise<T> {
    if (!/^\/workspaces(?:\?|$|\/[1-9][0-9]*$)/.test(config.url ?? '')) throw new ApiError('Invalid company request.')
    return (this.sessionClient ?? this).dispatch<T>(config, true, '/api/v2')
  }

  onUnauthorized(listener: () => void) {
    this.unauthorized.add(listener)
    return () => { this.unauthorized.delete(listener) }
  }

  forgetSession() {
    this.identityVersion++
    this.tokenVersion++
    this.token = undefined
    this.pendingToken = undefined
  }

  private csrf(): Promise<string> {
    if (this.token) return Promise.resolve(this.token)
    if (this.pendingToken) return this.pendingToken
    const version = this.tokenVersion
    const pending = this.transport.get<CsrfToken>('/auth/csrf').then(response => {
      if (version === this.tokenVersion) this.token = response.data.requestToken
      return response.data.requestToken
    }).catch(error => { throw asApiError(error) }).finally(() => {
      if (this.pendingToken === pending) this.pendingToken = undefined
    })
    this.pendingToken = pending
    return pending
  }

  async request<T>(config: AxiosRequestConfig, notifyUnauthorized = true): Promise<T> {
    if (this.workspaceId) {
      if (!/^\/(projects|tasks|dashboard|activity|members|audit|ownership|leave|policy|invitations|notifications|work|views|view-preferences|plan|export|closure|api-keys|webhooks)(?:[/?]|$)/.test(config.url ?? '')) throw new ApiError('Invalid company resource.')
      const signal = config.signal ? AbortSignal.any([config.signal as AbortSignal, this.controller.signal]) : this.controller.signal
      return this.sessionClient!.dispatch<T>({ ...config, signal }, notifyUnauthorized, '/api/v2/workspaces/' + this.workspaceId)
    }
    return this.dispatch<T>(config, notifyUnauthorized, '/api/v1')
  }

  private async dispatch<T>(config: AxiosRequestConfig, notifyUnauthorized: boolean, baseURL: string): Promise<T> {
    // Relative API paths only: never attach cookies/CSRF tokens to a caller-supplied origin.
    if (!config.url?.startsWith('/') || config.url.startsWith('//') || config.url.includes('\\'))
      throw new ApiError('Invalid API request.')
    if (config.signal?.aborted) throw new ApiError('The company changed. Please try again.')
    const identity = this.identityVersion
    const unsafe = !['get', 'head', 'options'].includes((config.method ?? 'get').toLowerCase())
    for (let attempt = 0; attempt < 2; attempt++) {
      try {
        const headers = AxiosHeaders.from(config.headers as RawAxiosHeaders | undefined)
        if (unsafe) headers.set('X-CSRF-TOKEN', await this.csrf())
        // A draft must not be sent under an identity that changed during token acquisition.
        if (config.signal?.aborted) throw new ApiError('The company changed. Please try again.')
        if (identity !== this.identityVersion) throw new ApiError('Your account changed. Please try again.')
        return (await this.transport.request<T>({ ...config, baseURL, withCredentials: true, headers })).data
      } catch (error) {
        const failure = asApiError(error)
        // Retry only an explicit CSRF rejection, never a network/server failure or an arbitrary write.
        if (attempt === 0 && unsafe && failure.status === 400 && failure.fields.csrf) {
          this.tokenVersion++
          this.token = undefined
          this.pendingToken = undefined
          continue
        }
        if (failure.status === 401 && notifyUnauthorized && identity === this.identityVersion)
          this.unauthorized.forEach(listener => listener())
        throw failure
      }
    }
    throw new ApiError('Please try the request again.')
  }

  accountCapabilities() { return this.request<AccountCapabilities>({ url: '/auth/capabilities' }, false) }
  accountSecurity() { return this.request<AccountSecurity>({ url: '/auth/security' }) }
  requestAccountMail(email: string, recovery: boolean) { return this.request<void>({ url: recovery ? '/auth/forgot-password' : '/auth/request-verification', method: 'post', data: { email } }, false) }
  confirmEmail(link: AccountToken) { return this.request<void>({ url: '/auth/confirm-email', method: 'post', data: link }, false) }
  resetPassword(values: AccountReset) { return this.request<void>({ url: '/auth/reset-password', method: 'post', data: values }, false) }
  changePassword(currentPassword: string, newPassword: string, signal?: AbortSignal, code?: string) { return this.request<void>({ url: '/auth/change-password', method: 'post', signal, data: { currentPassword, newPassword, ...(code ? { code } : {}) } }) }
  reauthenticate(currentPassword: string, signal?: AbortSignal, code?: string) { return this.request<void>({ url: '/auth/reauthenticate', method: 'post', signal, data: { currentPassword, ...(code ? { code } : {}) } }) }

  updateProfile(displayName: string) { return this.request<Profile>({ url: '/users/me', method: 'patch', data: { displayName } satisfies ProfileUpdate }) }

  currentUser() { return this.request<Profile>({ url: '/auth/me' }, false) }
  register(values: Registration) { return this.request<Profile>({ url: '/auth/register', method: 'post', data: values }, false) }

  async login(values: Credentials) {
    const user = await this.request<Profile>({ url: '/auth/login', method: 'post', data: values }, false)
    this.forgetSession()
    void this.csrf().catch(() => { /* The next write will retry token acquisition. */ })
    return user
  }

  async logout() {
    try { await this.request<void>({ url: '/auth/logout', method: 'post' }, false) }
    catch (error) { if (asApiError(error).status !== 401) throw error }
    this.forgetSession()
    void this.csrf().catch(() => { /* The next write will retry token acquisition. */ })
  }
}

export function createApiClient(adapter?: AxiosAdapter) {
  return new ApiClient(axios.create({
    baseURL: '/api/v1', withCredentials: true, timeout: 15_000,
    headers: { Accept: 'application/json' }, ...(adapter ? { adapter } : {}),
  }))
}

export const api = createApiClient()

export function revisionHeaders(version?: string) { return version ? { "X-Expected-Version": version } : {} }
