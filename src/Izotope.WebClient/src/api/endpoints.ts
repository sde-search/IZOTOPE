import { request } from './client';
import type {
  AiProgram, AiStatus, AntennaStatus, BlueprintCatalogItem, BlueprintMaterialRow,
  CargoState, ConstructionPlan, ConstructionStatus, CraftPlan, CraftStatus,
  CraftStatus as CraftStatusType, EntityDetails, EventRow, FuelState, MechanicsSchema,
  MiningStatus, OwnedObject, PlayerMe, PolarContact, PolarEcho, PolarSnapshot, PolarWave,
  PropertyCatalogItem, PulseResponse, RadarContactDetails, RadarDiscoveriesResponse,
  ShipBlueprintNode, SubstanceRow, TurnClock, WorldOverview,
  StopNavigationResponse, MountModuleResponse, UnmountModuleResponse,
  ContainerJettisonResponse, ContainerTransferResponse, DisintegrationStatus,
  PointCourseResponse, PlanetActionResponse,
} from './types';

export const api = {
  me: () => request<PlayerMe>('/api/auth/me'),
  objects: () => request<{ objects: OwnedObject[] }>('/api/mechanics/objects'),
  radar: (entityId: string, scope?: 'system' | 'galaxy') =>
    request<PolarSnapshot>(
      `/api/radar/polar?entityId=${encodeURIComponent(entityId)}${scope && scope !== 'system' ? `&scope=${encodeURIComponent(scope)}` : ''}`,
    ),
  radarContact: (targetEntityId: string, observerEntityId?: string) =>
    request<RadarContactDetails>(
      `/api/radar/contact/${encodeURIComponent(targetEntityId)}?observerEntityId=${encodeURIComponent(observerEntityId ?? '')}`,
    ),
  discoveries: (entityId: string) =>
    request<RadarDiscoveriesResponse>(`/api/radar/discoveries?entityId=${encodeURIComponent(entityId)}`),
  fuel: (entityId: string) =>
    request<FuelState>(`/api/ship/fuel?entityId=${encodeURIComponent(entityId)}`),
  cargo: (entityId: string) =>
    request<CargoState>(`/api/ship/cargo?entityId=${encodeURIComponent(entityId)}`),
  antenna: (entityId: string) =>
    request<AntennaStatus>(`/api/antenna/status?entityId=${encodeURIComponent(entityId)}`),
  setAntenna: (entityId: string, mode: string, idempotencyKey: string) =>
    request<AntennaStatus>('/api/antenna/mode', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, mode },
    }),
  clock: () => request<TurnClock>('/api/turns/clock'),
  overview: () => request<WorldOverview>('/api/world/overview'),
  events: (limit = 200) => request<EventRow[]>(`/api/events?limit=${limit}`),
  entity: (id: string) => request<EntityDetails>(`/api/world/entity/${encodeURIComponent(id)}`),
  substances: () => request<{ substances: SubstanceRow[] }>('/api/world/substances'),
  mechanics: () => request<MechanicsSchema[]>('/api/mechanics'),
  blueprintCatalog: () => request<BlueprintCatalogItem[]>('/api/blueprints'),
  shipBlueprint: () => request<ShipBlueprintNode>('/api/ship/blueprint'),
  properties: () => request<{ properties: PropertyCatalogItem[] }>('/api/dev/properties'),
  blueprintMaterials: () => request<BlueprintMaterialRow[]>('/api/dev/blueprint-materials'),
  constructionPlan: (entityId: string, blueprintId: string) =>
    request<ConstructionPlan>(
      `/api/mechanics/construction/plan?entityId=${encodeURIComponent(entityId)}&blueprintId=${encodeURIComponent(blueprintId)}`,
    ),
  constructionStatus: (entityId: string) =>
    request<ConstructionStatus>(
      `/api/mechanics/construction/status?entityId=${encodeURIComponent(entityId)}`,
    ),
  miningStatus: (entityId: string) =>
    request<MiningStatus>(
      `/api/mechanics/mining/status?entityId=${encodeURIComponent(entityId)}`,
    ),
  miningSettings: (
    body: { entityId: string; enabled?: boolean; substance?: number | null; key?: string },
    idempotencyKey: string,
  ) =>
    request<{
      entityId: string;
      enabled: boolean;
      keys: string[];
      substances: Record<string, number | null>;
    }>('/api/mechanics/mining/settings', {
      method: 'PUT',
      idempotencyKey,
      body,
    }),
  craftBlueprints: () =>
    request<{ blueprints: Array<{ blueprintId: string; name: string; category: string }> }>(
      '/api/mechanics/craft/blueprints',
    ),
  craftPlan: (entityId: string, blueprintId: string, key?: string) =>
    request<CraftPlan>(
      `/api/mechanics/craft/plan?entityId=${encodeURIComponent(entityId)}&blueprintId=${encodeURIComponent(blueprintId)}${key ? `&key=${encodeURIComponent(key)}` : ''}`,
    ),
  craftStatus: (entityId: string, key?: string) =>
    request<CraftStatusType>(
      `/api/mechanics/craft/status?entityId=${encodeURIComponent(entityId)}${key ? `&key=${encodeURIComponent(key)}` : ''}`,
    ),
  executeMechanic: (
    mechanicKey: string,
    entityId: string,
    fields: Record<string, unknown>,
    idempotencyKey: string,
  ) =>
    request<{ mechanic: string; entityId: string; applied: number }>(
      `/api/mechanics/${encodeURIComponent(mechanicKey)}/execute`,
      {
        method: 'POST',
        idempotencyKey,
        body: { entityId, fields },
      },
    ),
  tank: (
    entityId: string,
    direction: 'to_tank' | 'to_cargo',
    amount: string,
    idempotencyKey: string,
  ) =>
    api.executeMechanic('tank', entityId, { direction, amount }, idempotencyKey),
  course: (entityId: string, glyph: string, idempotencyKey: string, targetEntityId?: string) =>
    request<{ message: string; glyph: string; speed: number; targetEntityId?: string | null }>('/api/glyphs/course', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, glyph, ...(targetEntityId ? { targetEntityId } : {}) },
    }),
  heading: (entityId: string, headingDeg: number, hours: number, idempotencyKey: string) =>
    request<{ message: string; headingDeg: number; hours: number; speed: number }>(
      '/api/glyphs/heading',
      {
        method: 'POST',
        idempotencyKey,
        body: { entityId, headingDeg, hours },
      },
    ),
  pointCourse: (
    entityId: string,
    bearingMillideg: number,
    distance: number,
    idempotencyKey: string,
  ) =>
    request<PointCourseResponse>('/api/navigation/point', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, bearingMillideg, distance },
    }),
  land: (entityId: string, idempotencyKey: string) =>
    request<PlanetActionResponse>('/api/navigation/land', {
      method: 'POST',
      idempotencyKey,
      body: { entityId },
    }),
  takeoff: (entityId: string, idempotencyKey: string) =>
    request<PlanetActionResponse>('/api/navigation/takeoff', {
      method: 'POST',
      idempotencyKey,
      body: { entityId },
    }),
  stopNavigation: (entityId: string, idempotencyKey: string) =>
    request<StopNavigationResponse>('/api/navigation/stop', {
      method: 'POST',
      idempotencyKey,
      body: { entityId },
    }),
  mountModule: (shipEntityId: string, moduleEntityId: string, idempotencyKey: string) =>
    request<MountModuleResponse>('/api/modules/mount', {
      method: 'POST',
      idempotencyKey,
      body: { shipEntityId, moduleEntityId },
    }),
  unmountModule: (moduleEntityId: string, idempotencyKey: string) =>
    request<UnmountModuleResponse>('/api/modules/unmount', {
      method: 'POST',
      idempotencyKey,
      body: { moduleEntityId },
    }),
  jettisonContainer: (
    containerEntityId: string,
    items: Array<{ ledgerId: string; amount: string }>,
    idempotencyKey: string,
    shipEntityId?: string,
  ) =>
    request<ContainerJettisonResponse>('/api/containers/jettison', {
      method: 'POST',
      idempotencyKey,
      body: { shipEntityId, containerEntityId, items },
    }),
  transferContainer: (
    containerEntityId: string,
    action: 'take' | 'put',
    ledgerId: string,
    amount: string,
    idempotencyKey: string,
    observerEntityId?: string,
  ) =>
    request<ContainerTransferResponse>('/api/containers/transfer', {
      method: 'POST',
      idempotencyKey,
      body: { observerEntityId, containerEntityId, action, ledgerId, amount },
    }),
  disintegrationStatus: (entityId: string) =>
    request<DisintegrationStatus>(
      `/api/mechanics/disintegration/status?entityId=${encodeURIComponent(entityId)}`,
    ),
  disintegrationStart: (
    entityId: string,
    amount: string | undefined,
    sourceEntityId: string | undefined,
    idempotencyKey: string,
  ) =>
    request<DisintegrationStatus>('/api/mechanics/disintegration/start', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, amount, sourceEntityId },
    }),
  disintegrationStop: (entityId: string, idempotencyKey: string) =>
    request<DisintegrationStatus>('/api/mechanics/disintegration/stop', {
      method: 'POST',
      idempotencyKey,
      body: { entityId },
    }),
  pulse: (
    entityId: string,
    angleStart: number,
    angleEnd: number,
    idempotencyKey: string,
    mode?: 'system' | 'interstellar',
  ) =>
    request<PulseResponse>('/api/scan/pulse', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, angleStart, angleEnd, mode: mode ?? 'system' },
    }),
  chat: (
    entityId: string,
    angleStart: number,
    angleEnd: number,
    message: string,
    idempotencyKey: string,
  ) =>
    request<{ waveId: number; kind: string; maxRadius: number; speed: number }>('/api/scan/chat', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, angleStart, angleEnd, message },
    }),
  aiStatus: (entityId: string) =>
    request<AiStatus>(`/api/mechanics/ai/status?entityId=${encodeURIComponent(entityId)}`),
  aiSetProgram: (
    entityId: string,
    program: AiProgram,
    enabled: boolean | undefined,
    idempotencyKey: string,
  ) =>
    request<AiStatus>('/api/mechanics/ai/program', {
      method: 'PUT',
      idempotencyKey,
      body: { entityId, program, enabled },
    }),
  aiControl: (
    entityId: string,
    action: 'pause' | 'resume' | 'restart',
    idempotencyKey: string,
  ) =>
    request<AiStatus>('/api/mechanics/ai/control', {
      method: 'POST',
      idempotencyKey,
      body: { entityId, action },
    }),
  aiDeleteProgram: (entityId: string, idempotencyKey: string) =>
    request<{ entityId: string; cleared: boolean }>(
      `/api/mechanics/ai/program?entityId=${encodeURIComponent(entityId)}`,
      { method: 'DELETE', idempotencyKey },
    ),
};
