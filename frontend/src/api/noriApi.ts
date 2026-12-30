import axios from 'axios'
import type {
  AnalyzeRequirementResponse,
  AuthResponse,
  BuildResultDto,
  EnterpriseUpgradeReport,
  GeneratedFileDto,
  ProjectDetail,
  ProjectSummary,
  SpecificationDto,
  SystemStatus,
} from '../types'

const baseURL = import.meta.env.VITE_API_URL || 'http://localhost:5000/api'

export const api = axios.create({
  baseURL,
  timeout: 90000,
  headers: { 'Content-Type': 'application/json' },
})

api.interceptors.request.use((config) => {
  const token = localStorage.getItem('nori_token')
  if (token) {
    config.headers.Authorization = `Bearer ${token}`
  }
  return config
})

api.interceptors.response.use(
  (response) => response,
  (error) => {
    if (axios.isAxiosError(error) && error.response?.status === 401) {
      localStorage.removeItem('nori_token')
      localStorage.removeItem('nori_user')
    }
    return Promise.reject(error)
  },
)

export interface ListProjectsParams {
  search?: string
  status?: string
  page?: number
  pageSize?: number
  sortDir?: 'asc' | 'desc'
  signal?: AbortSignal
}

export const NoriApi = {
  getStatus: async (signal?: AbortSignal): Promise<SystemStatus> =>
    (await api.get('/system/status', { signal })).data,

  // Auth (JWT)
  register: async (name: string, email: string, password: string): Promise<AuthResponse> =>
    (await api.post('/auth/register', { name, email, password })).data,
  login: async (email: string, password: string): Promise<AuthResponse> =>
    (await api.post('/auth/login', { email, password })).data,

  // Projects
  listProjects: async (params?: ListProjectsParams): Promise<ProjectSummary[]> =>
    (
      await api.get('/projects', {
        params: params
          ? {
              search: params.search || undefined,
              status: params.status || undefined,
              page: params.page,
              pageSize: params.pageSize,
              sortDir: params.sortDir,
            }
          : undefined,
        signal: params?.signal,
      })
    ).data,
  createProject: async (projectName: string, description: string): Promise<ProjectSummary> =>
    (await api.post('/projects', { projectName, description })).data,
  updateProject: async (id: string, projectName: string, description: string): Promise<ProjectSummary> =>
    (await api.put(`/projects/${id}`, { projectName, description })).data,
  deleteProject: async (id: string): Promise<void> => {
    await api.delete(`/projects/${id}`)
  },
  getProject: async (id: string, signal?: AbortSignal): Promise<ProjectDetail> =>
    (await api.get(`/projects/${id}`, { signal })).data,

  // Stage 1: Requirements & Spec
  analyzeRequirement: async (projectId: string, prompt: string): Promise<AnalyzeRequirementResponse> =>
    (await api.post('/requirements/analyze', { projectId, prompt })).data,
  clarifyRequirement: async (
    projectId: string,
    answers: { questionId: string; question: string; answer: string }[],
  ) => (await api.post('/requirements/clarify', { projectId, answers })).data,
  generateSpecification: async (projectId: string, extraNotes?: string): Promise<SpecificationDto> =>
    (await api.post('/specifications/generate', { projectId, extraNotes })).data,
  updateSpecification: async (id: string, specificationJson: string): Promise<SpecificationDto> =>
    (await api.put(`/specifications/${id}`, { specificationJson })).data,
  approveSpecification: async (id: string): Promise<SpecificationDto> =>
    (await api.post(`/specifications/${id}/approve`)).data,

  // Stage 2: Generation, Files, Build, Preview, Follow-up
  generateApp: async (projectId: string) => (await api.post(`/generation/${projectId}`)).data,
  getFiles: async (projectId: string): Promise<GeneratedFileDto[]> =>
    (await api.get(`/projects/${projectId}/files`)).data,
  followUp: async (projectId: string, prompt: string) =>
    (await api.post(`/projects/${projectId}/follow-up`, { prompt })).data,
  buildProject: async (projectId: string): Promise<BuildResultDto> =>
    (await api.post(`/projects/${projectId}/build`)).data,
  getPreview: async (projectId: string) => (await api.get(`/projects/${projectId}/preview`)).data,

  // Stage 3: Enterprise Upgrade
  enterpriseUpgrade: async (projectId: string): Promise<EnterpriseUpgradeReport> =>
    (await api.post(`/projects/${projectId}/enterprise-upgrade`)).data,
  downloadEnterpriseZipUrl: (projectId: string) => `${baseURL}/projects/${projectId}/enterprise-upgrade/download`,

  // History
  getHistory: async (projectId: string) => (await api.get(`/projects/${projectId}/history`)).data,
}

export function extractApiError(err: unknown): string {
  if (axios.isAxiosError(err)) {
    const data = err.response?.data as { error?: string; setupHint?: string; buildError?: string } | undefined
    const rawMsg = data?.error || err.message || ''
    if (
      /high demand/i.test(rawMsg) ||
      err.response?.status === 503 ||
      /timeout of \d+ms exceeded/i.test(rawMsg) ||
      err.code === 'ECONNABORTED'
    ) {
      return 'Experienced high demand. Try again.'
    }
    if (
      /failed to generate json/i.test(rawMsg) ||
      /failed_generation/i.test(rawMsg) ||
      /groq api request failed/i.test(rawMsg) ||
      /gemini api request failed/i.test(rawMsg)
    ) {
      return 'Faced problem, try again.'
    }
    if (data?.error) {
      return data.setupHint ? `${data.error}\n${data.setupHint}` : data.buildError ? `${data.error}\n${data.buildError}` : data.error
    }
    return err.message
  }
  return err instanceof Error ? err.message : 'Unexpected error'
}
