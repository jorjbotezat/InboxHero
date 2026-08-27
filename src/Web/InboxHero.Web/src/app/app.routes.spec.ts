import { routes } from './app.routes';

describe('application routes', () => {
  it('exposes invitation acceptance as a public lazy-loaded route', () => {
    const route = routes.find(candidate => candidate.path === 'auth/accept-invitation');

    expect(route).toBeDefined();
    expect(route?.canActivate).toBeUndefined();
    expect(route?.loadComponent).toBeDefined();
  });
});
