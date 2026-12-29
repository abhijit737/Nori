export interface SystemStatus {
  appName: string
  aiConfigured: boolean
  aiProvider: string
  aiModel: string
  databaseProvider: string
  dockerAvailable: boolean
  executionMode: string
}

export interface AuthResponse {
  token: string
  userId: string
  name: string
  email: string
  role: string
}

export interface ProjectSummary {
  id: string
  projectName: string
  description: string
  status: string
  previewUrl?: string | null
  latestVersion: number
  createdAt: string
}

export interface ClarificationQuestion {
  id: string
  question: string
  rationale: string
  suggestedOptions: string[]
}

export interface AnalyzeRequirementResponse {
  projectId: string
  summary: string
  ambiguities: string[]
  questions: ClarificationQuestion[]
  aiModel: string
}

export interface EntitySpec {
  name: string
  properties: string[]
}

export interface ApplicationSpecification {
  applicationName: string
  description: string
  users: string[]
  screens: string[]
  features: string[]
  entities: EntitySpec[]
  businessRules: string[]
  apiRequirements: string[]
}

export interface SpecificationDto {
  id: string
  projectId: string
  specificationJson: string
  isApproved: boolean
  approvedAt?: string | null
  createdAt: string
}

export interface GeneratedFileDto {
  filePath: string
  content: string
  versionNumber: number
  updatedAt: string
}

export interface BuildResultDto {
  buildStatus: string
  executionMode: string
  previewUrl?: string | null
  outputLog: string
  errorMessage?: string | null
}

export interface BuildHistoryDto {
  id: string
  versionNumber: number
  buildStatus: string
  outputLog: string
  errorMessage?: string | null
  executionMode: string
  createdAt: string
}

export interface ProjectVersionDto {
  id: string
  versionNumber: number
  summary: string
  createdAt: string
}

export interface ConversationDto {
  id: string
  stage: string
  prompt: string
  response: string
  createdAt: string
}

export interface EnterpriseCheckItem {
  area: string
  status: string
  details: string
  requiresHumanReview: boolean
}

export interface EnterpriseUpgradeReport {
  projectName: string
  upgradedAtUtc: string
  overallStatus: string
  items: EnterpriseCheckItem[]
  securityFindings: string[]
  nextSteps: string[]
  disclaimer: string
}

export interface UpgradeHistoryDto {
  id: string
  upgradeStatus: string
  reportJson: string
  hasZip: boolean
  createdAt: string
}

export interface ProjectDetail {
  id: string
  projectName: string
  description: string
  status: string
  previewUrl?: string | null
  latestVersion: number
  createdAt: string
  latestSpecification?: SpecificationDto | null
  conversations: ConversationDto[]
  builds: BuildHistoryDto[]
  versions: ProjectVersionDto[]
  upgrades: UpgradeHistoryDto[]
}
