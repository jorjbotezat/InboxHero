import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { UnauthorizedComponent } from './unauthorized.component';
import { AuthService } from '../../../core/auth/auth.service';

describe('UnauthorizedComponent', () => {
  let component: UnauthorizedComponent;
  let fixture: ComponentFixture<UnauthorizedComponent>;
  let authServiceSpy: jasmine.SpyObj<AuthService>;

  beforeEach(async () => {
    authServiceSpy = jasmine.createSpyObj('AuthService', ['logout']);

    await TestBed.configureTestingModule({
      imports: [UnauthorizedComponent],
      providers: [
        { provide: AuthService, useValue: authServiceSpy }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(UnauthorizedComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should render the access restricted title and explanation message', () => {
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.brand-name')?.textContent).toContain('Access Restricted');
    expect(compiled.querySelector('.tagline')?.textContent).toContain(
      "You are authenticated, but you don't have access to any workspaces. Please contact your system administrator."
    );
  });

  it('should call authService.logout() when Back to Login button is clicked', () => {
    const button = fixture.debugElement.query(By.css('.login-button'));
    expect(button).toBeTruthy();

    button.nativeElement.click();
    expect(authServiceSpy.logout).toHaveBeenCalledTimes(1);
  });
});
