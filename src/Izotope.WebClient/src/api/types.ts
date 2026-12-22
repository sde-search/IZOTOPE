export interface ApiErrorBody {
  error?: string;
  errors?: string[];
}

export class ApiError extends Error {
  readonly status: number;
  readonly body: ApiErrorBody;

  constructor(status: number, body: ApiErrorBody, message?: string) {
    super(message ?? body.error ?? `HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.body = body;
  }

  get displayMessage(): string {
    if (this.body.errors?.length) return this.body.errors.join('; ');
    return this.body.error || this.message;
  }
}

export interface PlayerMe {
  playerId: string;
  displayName: string;
  shipEntityId: string;
  keyPrefix: string;
}

export interface DevKeyResponse {
  apiKey: string;
}

export interface MountedModule {
  id: string;
  name: string;
  blueprintId?: string | null;
  mass: string;
  mechanics: string[];
}

export const MAX_MOUNTED_MODULES = 6;

export interface OwnedObject {
  id: string;
  name: string;
  displayName: string | null;
  templateName: string;
  blueprintId: string | null;
  glyph: string;
  parentEntityId?: string | null;
  parentName?: string | null;
  mountedModules?: MountedModule[];
  isShip: boolean;
  hasAi: boolean;
  hasMining: boolean;
  hasCargo: boolean;
  hasSpeed: boolean;
  inTransit?: boolean;
  courseMode?: string;
  planetStatus?: string;
  planetId?: string | null;
  planetName?: string | null;
  mechanics: string[];
}

export interface MountModuleResponse {
  shipEntityId: string;
  shipName: string;
  moduleEntityId: string;
  moduleName: string;
  mountedCount: number;
  maxSlots: number;
}

export interface UnmountModuleResponse {
  shipEntityId: string;
  moduleEntityId: string;
  moduleName: string;
  mounted: boolean;
}

export interface PublicContainerInfo {
  isPublic: boolean;
  canInteract: boolean;
  interactRadius: number;
}

export interface ContainerTransferredItem {
  ledgerId: string;
  name: string;
  amount: string;
}

export interface ContainerJettisonResponse {
  shipEntityId: string;
  containerEntityId: string;
  containerName: string;
  glyph: string;
  transferredItems: ContainerTransferredItem[];
  containerUsed: string;
  containerCapacity: string;
  shipUsed: string;
  shipOverCapacity: boolean;
}

export interface ContainerTransferResponse {
  shipEntityId: string;
  containerEntityId: string;
  action: 'take' | 'put';
  ledgerId: string;
  amount: string;
  containerUsed: string;
  containerCapacity: string;
  shipUsed: string;
  shipCapacity: string;
  shipOverCapacity: boolean;
}

export interface DisintegrationDevice {
  entityId: string;
  name: string;
  templateName: string;
  blueprintId?: string | null;
  propertyId?: string | null;
  hasMechanic: boolean;
  usefulMass: string;
  efficiencyPermille: number;
  ratePerHour: string;
}

export interface DisintegrationSource {
  entityId: string;
  name: string;
  templateName: string;
  distance: string;
  maxDistance: string;
  inRange: boolean;
}

export interface DisintegrationSettingsView {
  rate: number;
  yieldPermille: number;
  inputSubstance: number;
  outputSubstance: number;
  inputName: string;
  outputName: string;
}

export interface DisintegrationInput {
  ledgerId: number;
  name: string;
  available: string;
  balance: string;
  installed: string;
}

export interface DisintegrationOutput {
  ledgerId: number;
  name: string;
  balance: string;
  cargoAvailable: string;
}

export interface DisintegrationOrder {
  sourceEntityId: string;
  initial: string;
  remaining: string;
  processed: string;
  startedTurn: number;
  lastTickTurn: number;
  paused: boolean;
  pauseReason?: string | null;
  remainingSeconds: string;
}

export interface DisintegrationPreview {
  amount: string;
  output: string;
  loss: string;
  seconds: string;
}

export interface DisintegrationStatus {
  entityId: string;
  hasDevice: boolean;
  mode: string;
  device?: DisintegrationDevice | null;
  source?: DisintegrationSource | null;
  settings: DisintegrationSettingsView;
  input: DisintegrationInput;
  output: DisintegrationOutput;
  ratePerHour: string;
  order?: DisintegrationOrder | null;
  paused: boolean;
  pauseReason?: string | null;
  canStart: boolean;
  blockedReasons: string[];
  preview: DisintegrationPreview;
}

export interface RadarContactMountedModule {
  id: string;
  name: string;
  blueprintId?: string | null;
  mass: string;
  mechanics: string[];
}

export interface OrbitInfo {
  starEntityId: string;
  radius: number;
  periodHours: number;
  phasePermille: number;
  epochTurn: number;
}

export interface PolarObserver {
  entityId: string;
  displayName?: string | null;
  templateName?: string | null;
  currentGlyph: string;
  inTransit: boolean;
  isDrifting?: boolean;
  courseMode: string;
  targetGlyph?: string | null;
  targetEntityId?: string | null;
  targetName?: string | null;
  targetBearingDeg?: number | null;
  targetDistance?: number | null;
  remainingSeconds?: number | null;
  planetStatus?: string;
  planetId?: string | null;
  planetName?: string | null;
  headingDeg?: number | null;
  speed: number;
  maxSpeed: number;
  speedUnit: string;
  remainingDistance: string;
  estimatedArrivalUtc?: string | null;
  antenna: PolarAntenna;
}

export interface PointCourseResponse {
  entityId: string;
  mode: string;
  targetGlyph: string;
  bearingDeg: number;
  distance: number;
  speed: number;
}

export interface PlanetActionResponse {
  entityId: string;
  planetStatus: string;
  planetId?: string | null;
  planetName?: string | null;
}

export interface PolarAntenna {
  mode: string;
  online: boolean;
  offlineUntilTurn: number;
  listening: boolean;
  exposed: boolean;
}

export interface PolarContact {
  entityId?: string;
  glyph: string;
  bearingDeg: number;
  distance: number;
  explored: boolean;
  kind: string;
  source?: 'charted' | 'own' | 'passive' | string;
  name?: string | null;
  primaryColor?: string | null;
  accentColor?: string | null;
  hasRings?: boolean;
  inTransit?: boolean;
  courseMode?: string | null;
  headingDeg?: number | null;
  targetGlyph?: string | null;
  speed?: number | null;
  orbit?: OrbitInfo | null;
}

export interface PolarInterstellarScanner {
  available: boolean;
  reason?: string | null;
  requiresIdle: boolean;
  baseRange360: number;
  maxBeamRange: number;
  waveSpeedUnitsPerSec: number;
  pulseSubstanceId: number;
  pulseCost: string;
  pulseCostMultiplier: number;
  availableProtium: string;
  resourceSource: string;
  mountedModuleNames?: string[];
}

export interface PolarScanner {
  nearPassiveRadius: number;
  baseRange360: number;
  maxBeamRange: number;
  minSectorDeg: number;
  scannerPowerPercent: number;
  pulseFuelCost: number;
  cargoProtium?: string;
  hasCargo?: boolean;
  hasTank?: boolean;
  effectivePulseFuelCost?: string;
  interstellar?: PolarInterstellarScanner;
}

export interface PolarActiveScan {
  active: boolean;
  waveId?: number;
  kind?: string;
  angleStart?: number;
  angleEnd?: number;
  currentRadius?: number;
  maxRadius?: number;
  expiresAtUtc?: string;
  pendingEchoes?: number;
}

export interface RadarContactSubstance {
  substanceId: string;
  name: string;
  tier: number;
  amount: string;
  sharePermille: number;
}

export interface RadarContactNavigation {
  inTransit: boolean;
  courseMode: string;
  targetGlyph?: string | null;
  headingDeg?: number | null;
  speed: number;
  maxSpeed: number;
  speedUnit: string;
  remainingDistance: string;
  estimatedArrivalUtc?: string | null;
  isDrifting: boolean;
}

export interface RadarContactFuel {
  protium: string;
  tankCapacity: string;
  cargoProtium: string;
  slag: string;
  burnPerHour: string;
  harvestPerHour: string;
  inTransit: boolean;
}

export interface RadarContactCargoItem {
  ledgerId: string;
  name: string;
  tier: number;
  amount: string;
}

export interface RadarContactCargo {
  used: string;
  capacity: string;
  overCapacity: boolean;
  items: RadarContactCargoItem[];
}

export interface RadarDiscoveryItem {
  entityId: string;
  name: string;
  kind: string;
  glyph: string;
  distance: number;
  bearingDeg: number;
  primaryColor?: string | null;
  accentColor?: string | null;
  hasRings?: boolean;
  discoveredAtUtc?: string | null;
  lastScannedAtUtc?: string | null;
  totalMass: string | null;
  tiers: number[];
  composition: RadarContactSubstance[];
  compositionSource: string;
  systemEntityId?: string | null;
  systemName?: string | null;
  orbit?: OrbitInfo | null;
}

export interface RadarDiscoveriesResponse {
  discoveries: RadarDiscoveryItem[];
  entityId?: string;
  serverUtc?: string;
}

export interface RadarContactDetails {
  entityId: string;
  glyph: string;
  kind: string;
  name: string;
  source: string;
  discoveredAtUtc?: string | null;
  bearingDeg: number;
  distance: number;
  totalMass: string | null;
  compositionSource?: string;
  blueprintCode?: string | null;
  extractable: boolean;
  tiers: number[];
  composition: RadarContactSubstance[];
  properties: string[];
  navigation?: RadarContactNavigation | null;
  fuel?: RadarContactFuel | null;
  cargo?: RadarContactCargo | null;
  mountedOnEntityId?: string | null;
  mountedOnName?: string | null;
  mountedModules?: RadarContactMountedModule[] | null;
  container?: PublicContainerInfo | null;
  orbit?: OrbitInfo | null;
}

export interface PolarWave {
  waveId: number;
  kind: string;
  isOwn: boolean;
  originGlyph: string;
  originBearingDeg: number;
  originDistance: number;
  angleStart: number;
  angleEnd: number;
  currentRadius: number;
  maxRadius: number;
  speedPerTick: number;
  waveSpeedUnitsPerSec: number;
  emittedAtUtc: string;
  anchorUtc: string;
  expiresAtUtc: string;
}

export interface PolarEcho {
  echoId: number;
  waveId: number;
  entityId?: string;
  glyph: string;
  charted?: boolean;
  bearingDeg: number;
  distance: number;
  headingDeg?: number | null;
  signalStrength: number;
  signatureClass: string;
  discoveryStatus?: 'new' | 'repeat' | 'transient' | string;
  detectedAtUtc: string;
  expiresAtUtc: string;
}

export interface PolarSnapshot {
  serverUtc: string;
  currentTurn: number;
  simSeconds?: number;
  nextTickUtc?: string | null;
  tickIntervalSeconds: number;
  observer: PolarObserver;
  passiveRadius: number;
  scanner?: PolarScanner;
  activeScan?: PolarActiveScan | null;
  contacts: PolarContact[];
  waves: PolarWave[];
  echoes: PolarEcho[];
}

export interface PulseResponse {
  waveId: number;
  kind: string;
  maxRadius: number;
  speed: number;
  angleStart?: number;
  angleEnd?: number;
  sectorWidth?: number;
  scannerPowerPercent?: number;
  speedPerSec?: number;
  fuelSource?: string;
  fuelSpent?: string;
  cargoProtium?: string;
  fuelPayerEntityId?: string | null;
  resourceSource?: string | null;
  energyCostStub?: string;
}

export interface StopNavigationResponse {
  entityId: string;
  mode: 'idle';
  fuelBurned: string;
  slagProduced: string;
  fillAfter: string;
  cargoProtiumAfter: string;
}

export interface FuelState {
  protium: string;
  tankCapacity: string;
  cargoProtium: string;
  balanceProtium?: string;
  installedCell101?: string;
  freeTankReserve?: string;
  slag: string;
  inTransit: boolean;
  antennaMode: string;
  burnPerHour: string;
  harvestPerHour: string;
  burnSubstance: number;
  wasteSubstance: number;
  harvestSubstance: number;
  harvestRadius: number;
  massMode: string;
  mass: string;
  totalMass: string;
  cargoMass: string;
  modifiers: number;
}

export interface CargoLine {
  ledgerId: number;
  name: string;
  amount: string;
}

export interface CargoState {
  capacity: string;
  capacitySource: string;
  used: string;
  overCapacity: boolean;
  lines: CargoLine[];
}

export interface AntennaStatus {
  mode: string;
  offlineUntilTurn: number;
  offlineUntilUtc?: string | null;
  online: boolean;
  currentTurn: number;
  range: number;
  beam: number;
  sketch: boolean;
}

export interface TickMetrics {
  lastTickMs: number;
  p95TickMs: number;
  activeEntities: number;
  lastDbWrites: number;
  phaseMs: Record<string, number>;
}

export interface TurnClock {
  currentTurn: number;
  autoTickEnabled: boolean;
  intervalSeconds: number;
  nextTickUtc?: string | null;
  secondsUntilNextTick: number;
  allowManualTick: boolean;
  simulationMode?: string;
  dtSeconds?: number;
  metrics?: TickMetrics | null;
}

export interface WorldOverview {
  isWorldGenerated: boolean;
  conservationSummary?: {
    isBalanced: boolean;
    totalEmitted?: string;
    allocatedToEntities?: string;
    remainingFreeSpace?: string;
  } | null;
  playerShip?: { entityId: string; glyph: string } | null;
}

export interface EventRow {
  id: number;
  turn: number;
  kind: string;
  message: string;
  createdAt: string;
}

export interface EntityDetails {
  id: string;
  name: string;
  templateName: string;
  blueprintId?: string | null;
  parentEntityId?: string | null;
  glyph: string;
  totalMass: string;
  composition: Array<{ ledgerId: string; name: string; amount: string }>;
  properties: string[];
}

export interface SubstanceRecipeInput {
  ledgerId: string;
  name: string;
  amount: number;
}

export interface SubstanceRecipePrecursor {
  ledgerId: string;
  name: string;
  amount: string;
}

export interface SubstanceRecipe {
  outputAmount: number;
  inputs: SubstanceRecipeInput[];
  batch: string;
  precursors: SubstanceRecipePrecursor[];
}

export interface SubstanceTraits {
  density: number;
  conductivity: number;
  thermalResistance: number;
  shielding: number;
  energyOutput: number;
  quantumFactor: number;
  bioCompatibility: number;
  decayPower: number;
}

export interface SubstanceRow {
  ledgerId: string;
  name: string;
  tier: string;
  created: string;
  free: string;
  vault: string;
  entropy: string;
  balanced: boolean;
  recipe?: SubstanceRecipe | null;
  traits?: SubstanceTraits | null;
  isSlag?: boolean;
  spendable?: boolean;
}

export interface BlueprintCatalogItem {
  blueprintId: string;
  displayName?: string | null;
  name?: string;
  category: string;
  resultTemplate?: string;
  source?: string;
  roles?: string[];
}

export interface ConstructionPlanItem {
  ledgerId: number;
  name: string;
  minMass: string;
  available: string;
  enough: boolean;
}

export interface ConstructionPlan {
  entityId: string;
  blueprintId: string;
  blueprintName: string;
  category: string;
  domain: string;
  required: ConstructionPlanItem[];
  totalMinMass: string;
  queue: { used: number; max: number };
  rate: number;
  radius: number;
  tickUnit: string;
  estimatedTicks: number;
  canBuild: boolean;
  reasons: string[];
}

export interface ConstructionStatusOrder {
  id: string;
  blueprintId: string;
  name: string;
  progress: string;
  totalMass: string;
  remainingMass: string;
  remainingTicks: string;
  remainingSeconds?: string;
  targetEntityId?: string | null;
}

export interface ConstructionStatus {
  entityId: string;
  orders: ConstructionStatusOrder[];
  queue: { used: number; max: number };
  tickUnit: string;
}

export interface MiningSubstanceOption {
  ledgerId: number;
  name: string;
}

export interface MiningProgress {
  value: string;
  scale: number;
  permille: number;
}

export interface MiningChannel {
  key: string;
  tier: number;
  enabled: boolean;
  covered: boolean;
  efficiencyPermille: number;
  powerSubstance: number;
  powerSharePermille: number;
  radiusDays: number;
  radiusUnits: number;
  selectedSubstance?: number | null;
  selectedSubstanceName?: string | null;
  allowedSubstances: MiningSubstanceOption[];
  nominalRatePerHour: string;
  effectiveNumeratorPerHour: string;
  effectiveRateMilliPerHour: string;
  progress: MiningProgress;
  target?: {
    id: string;
    name: string;
    displayName: string;
    templateName: string;
    glyph: string;
    distanceUnits: number;
    inRange: boolean;
    distanceFactorPermille: number;
  } | null;
  destination: {
    kind: string;
    entityId?: string | null;
    limited: boolean;
    capacity?: string | null;
    used?: string | null;
    free?: string | null;
  };
  blockedReasons: string[];
}

export interface MiningStatus {
  entityId: string;
  channels: MiningChannel[];
}

export interface CraftPlantItem {
  ledgerId: number;
  name: string;
  need: string;
  available: string;
  enough: boolean;
}

export interface CraftPlan {
  mechanicKey: string;
  blueprintId: string;
  blueprintName: string;
  category: string;
  required: CraftPlantItem[];
  totalMass: string;
  busy: boolean;
  activeOrder: boolean;
  rate: number;
  effectiveRate: number;
  estimatedTicks: number;
  canCraft: boolean;
  reasons: string[];
  fuel: {
    substance: number;
    name: string;
    available: string;
    perHour: number;
    enough: boolean;
  };
}

export interface CraftOrder {
  blueprintId: string;
  name: string;
  category: string;
  progress: string;
  totalMass: string;
  remainingMass: string;
  remainingHours: number;
  blocked: boolean;
  blockReason?: string | null;
  fuelPerHour: number;
  fuelAvailable: string;
  rate: number;
  effectiveRate: number;
}

export interface CraftStatus {
  mechanicKey: string;
  order: CraftOrder | null;
}

export interface AiStep {
  type: 'fly_to' | 'mine' | 'wait' | string;
  glyph?: string;
  hours?: number;
  property?: string;
}

export interface AiProgram {
  name: string;
  repeat: boolean;
  steps: AiStep[];
}

export interface AiStatus {
  entityId: string;
  hasAiProperty: boolean;
  program?: AiProgram | null;
  enabled: boolean;
  status: string;
  message: string;
  stepIndex: number;
  stepsTotal: number;
  currentStep?: AiStep | null;
  lastTickTurn: number;
  automatableProperties: Array<{ id: string; title: string; reader: string }>;
  availableActions: string[];
}

export interface MechanicsSchema {
  key: string;
  title: string;
  description: string;
  parameters: Array<{
    name: string;
    title: string;
    kind: string;
    defaultValue?: string;
    description?: string;
    unit?: string;
    options?: string[];
    optionLabels?: string[];
  }>;
  commands?: Array<{
    name: string;
    title: string;
    kind: string;
    required: boolean;
    description?: string;
    unit?: string;
    options?: string[];
    optionLabels?: string[];
  }> | null;
  stateful?: boolean;
  turn?: boolean;
}

export interface PropertyCatalogItem {
  id: string;
  title: string;
  draft: boolean;
  reader: string;
  description: string;
  automatable: boolean;
  params: Record<string, string>;
  substances: Array<number | string>;
}

export interface BlueprintMaterialRow {
  ledgerId: number;
  name: string;
  tier: number;
  shares: Record<string, number>;
}

export interface ShipBlueprintNode {
  blueprintId: string;
  materials?: Record<string, { ledgerId: number; mass: string }> | null;
  children?: Record<string, ShipBlueprintNode> | null;
  stats: Record<string, unknown>;
}
