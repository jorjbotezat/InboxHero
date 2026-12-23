import { JourneyNodeDefinition } from '../models/journey.model';

export const NODE_WIDTH = 240;
export const NODE_HEIGHT = 96;
const HORIZONTAL_GAP = 72;
const VERTICAL_GAP = 104;
const CANVAS_PADDING = 64;

export type EdgeBranchKind = 'next' | 'true' | 'false';

export interface LayoutNode {
  node: JourneyNodeDefinition;
  x: number;
  y: number;
  row: number;
  col: number;
}

export interface LayoutEdge {
  id: string;
  sourceId: string;
  targetId: string;
  branch: EdgeBranchKind;
  label?: 'Yes' | 'No';
  path: string;
  midX: number;
  midY: number;
}

export interface LayoutAddSlot {
  id: string;
  sourceId: string;
  branch: EdgeBranchKind;
  label?: 'Yes' | 'No';
  x: number;
  y: number;
  connectorPath: string;
}

export interface JourneyDagLayout {
  nodes: LayoutNode[];
  edges: LayoutEdge[];
  addSlots: LayoutAddSlot[];
  width: number;
  height: number;
}

export function computeJourneyDagLayout(nodes: JourneyNodeDefinition[]): JourneyDagLayout {
  if (nodes.length === 0) {
    return { nodes: [], edges: [], addSlots: [], width: 640, height: 400 };
  }

  const nodeMap = new Map<string, JourneyNodeDefinition>(nodes.map(n => [n.id, n]));
  const root = nodes.find(n => n.type === 'Trigger') ?? nodes[0];
  const rowById = assignTopologicalRows(root, nodes, nodeMap);
  const rows = groupNodesByRow(nodes, rowById);

  const maxCols = Math.max(1, ...rows.map(r => r.length));
  const contentWidth = maxCols * NODE_WIDTH + (maxCols - 1) * HORIZONTAL_GAP;
  const width = Math.max(760, contentWidth + CANVAS_PADDING * 2);

  const layoutNodes: LayoutNode[] = [];
  const positionById = new Map<string, LayoutNode>();

  rows.forEach((rowNodes, rowIndex) => {
    const rowWidth = rowNodes.length * NODE_WIDTH + (rowNodes.length - 1) * HORIZONTAL_GAP;
    const startX = (width - rowWidth) / 2;
    const y = CANVAS_PADDING + rowIndex * (NODE_HEIGHT + VERTICAL_GAP);

    rowNodes.forEach((node, colIndex) => {
      const x = startX + colIndex * (NODE_WIDTH + HORIZONTAL_GAP);
      const positioned: LayoutNode = { node, x, y, row: rowIndex, col: colIndex };
      layoutNodes.push(positioned);
      positionById.set(node.id, positioned);
    });
  });

  const { edges, addSlots } = buildEdgesAndSlots(layoutNodes, positionById);
  const maxSlotY = addSlots.reduce((acc, s) => Math.max(acc, s.y + 40), 0);
  const height = Math.max(
    480,
    CANVAS_PADDING * 2 + rows.length * NODE_HEIGHT + Math.max(0, rows.length - 1) * VERTICAL_GAP + 64,
    maxSlotY + CANVAS_PADDING
  );

  return { nodes: layoutNodes, edges, addSlots, width, height };
}

function assignTopologicalRows(
  root: JourneyNodeDefinition,
  nodes: JourneyNodeDefinition[],
  nodeMap: Map<string, JourneyNodeDefinition>
): Map<string, number> {
  const rowById = new Map<string, number>([[root.id, 0]]);
  const queue: string[] = [root.id];
  const maxIterations = nodes.length * nodes.length + 10;
  let iterations = 0;

  while (queue.length > 0 && iterations < maxIterations) {
    iterations++;
    const currentId = queue.shift()!;
    const current = nodeMap.get(currentId);
    if (!current) {
      continue;
    }

    const nextRow = (rowById.get(currentId) ?? 0) + 1;
    for (const targetId of getOutgoingIds(current)) {
      if (!nodeMap.has(targetId)) {
        continue;
      }

      const existingRow = rowById.get(targetId);
      if (existingRow === undefined || nextRow > existingRow) {
        rowById.set(targetId, nextRow);
        queue.push(targetId);
      }
    }
  }

  let fallbackRow = Math.max(0, ...rowById.values()) + 1;
  for (const node of nodes) {
    if (!rowById.has(node.id)) {
      rowById.set(node.id, fallbackRow++);
    }
  }

  return rowById;
}

function groupNodesByRow(
  nodes: JourneyNodeDefinition[],
  rowById: Map<string, number>
): JourneyNodeDefinition[][] {
  const maxRow = Math.max(0, ...rowById.values());
  const rows: JourneyNodeDefinition[][] = Array.from({ length: maxRow + 1 }, () => []);

  for (const node of nodes) {
    const row = rowById.get(node.id) ?? 0;
    rows[row].push(node);
  }

  return rows;
}

function buildEdgesAndSlots(
  layoutNodes: LayoutNode[],
  positionById: Map<string, LayoutNode>
): { edges: LayoutEdge[]; addSlots: LayoutAddSlot[] } {
  const edges: LayoutEdge[] = [];
  const addSlots: LayoutAddSlot[] = [];

  for (const src of layoutNodes) {
    const branches: Array<{ branch: EdgeBranchKind; targetId?: string | null; label?: 'Yes' | 'No'; offsetX: number }> =
      src.node.type === 'Condition'
        ? [
            { branch: 'true', targetId: src.node.trueNodeId, label: 'Yes', offsetX: -NODE_WIDTH * 0.25 },
            { branch: 'false', targetId: src.node.falseNodeId, label: 'No', offsetX: NODE_WIDTH * 0.25 }
          ]
        : [{ branch: 'next', targetId: src.node.nextNodeId, offsetX: 0 }];

    for (const b of branches) {
      const startX = src.x + NODE_WIDTH / 2 + b.offsetX;
      const startY = src.y + NODE_HEIGHT;
      const target = b.targetId ? positionById.get(b.targetId) : undefined;

      if (target) {
        const endX = target.x + NODE_WIDTH / 2;
        const endY = target.y;
        const ctrlY = (startY + endY) / 2;
        edges.push({
          id: `${src.node.id}-${b.branch}-${target.node.id}`,
          sourceId: src.node.id,
          targetId: target.node.id,
          branch: b.branch,
          label: b.label,
          path: `M ${startX} ${startY} C ${startX} ${ctrlY}, ${endX} ${ctrlY}, ${endX} ${endY}`,
          midX: (startX + endX) / 2,
          midY: ctrlY
        });
      } else {
        const slotX = startX;
        const slotY = startY + 52;
        addSlots.push({
          id: `slot-${src.node.id}-${b.branch}`,
          sourceId: src.node.id,
          branch: b.branch,
          label: b.label,
          x: slotX,
          y: slotY,
          connectorPath: `M ${startX} ${startY} L ${slotX} ${slotY - 14}`
        });
      }
    }
  }

  return { edges, addSlots };
}

function getOutgoingIds(node: JourneyNodeDefinition): string[] {
  if (node.type === 'Condition') {
    return [node.trueNodeId, node.falseNodeId].filter((id): id is string => Boolean(id));
  }

  return node.nextNodeId ? [node.nextNodeId] : [];
}
