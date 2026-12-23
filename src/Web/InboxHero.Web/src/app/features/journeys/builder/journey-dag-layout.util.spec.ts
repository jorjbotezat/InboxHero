import { describe, expect, it } from 'vitest';
import { computeJourneyDagLayout } from './journey-dag-layout.util';
import { JourneyNodeDefinition } from '../models/journey.model';

describe('computeJourneyDagLayout', () => {
  it('assigns topological rows and generates Yes/No edges for a converging DAG', () => {
    const nodes: JourneyNodeDefinition[] = [
      { id: 't1', type: 'Trigger', nextNodeId: 'c1', triggerType: 'ContactCreated' },
      { id: 'c1', type: 'Condition', trueNodeId: 'e1', falseNodeId: 'd1', conditionKind: 'Engagement' },
      { id: 'e1', type: 'SendEmail', nextNodeId: 'e2', campaignId: 'camp-1' },
      { id: 'd1', type: 'Delay', nextNodeId: 'e2', durationValue: 2, durationUnit: 'Hours' },
      { id: 'e2', type: 'SendEmail', campaignId: 'camp-2' }
    ];

    const layout = computeJourneyDagLayout(nodes);

    expect(layout.nodes).toHaveLength(5);
    const byId = new Map(layout.nodes.map(n => [n.node.id, n]));
    expect(byId.get('t1')?.row).toBe(0);
    expect(byId.get('c1')?.row).toBe(1);
    expect(byId.get('e1')?.row).toBe(2);
    expect(byId.get('d1')?.row).toBe(2);
    expect(byId.get('e2')?.row).toBe(3);

    expect(layout.edges.find(e => e.sourceId === 'c1' && e.branch === 'true')?.label).toBe('Yes');
    expect(layout.edges.find(e => e.sourceId === 'c1' && e.branch === 'false')?.label).toBe('No');
    expect(layout.addSlots).toHaveLength(1);
    expect(layout.addSlots[0].sourceId).toBe('e2');
  });

  it('produces two open add slots for an unconnected Condition node', () => {
    const nodes: JourneyNodeDefinition[] = [
      { id: 't1', type: 'Trigger', nextNodeId: 'c1', triggerType: 'ContactCreated' },
      { id: 'c1', type: 'Condition', conditionKind: 'Engagement' }
    ];

    const layout = computeJourneyDagLayout(nodes);

    expect(layout.addSlots).toHaveLength(2);
    expect(layout.addSlots.map(s => s.label)).toEqual(['Yes', 'No']);
  });
});
