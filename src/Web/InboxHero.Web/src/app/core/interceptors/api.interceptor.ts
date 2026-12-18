import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { RuntimeConfigService } from '../config/runtime-config.service';

export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  const runtimeConfig = inject(RuntimeConfigService);

  // Only add base URL if the request URL is relative
  if (!req.url.startsWith('http')) {
    // Don't set Content-Type for FormData — the browser must set
    // multipart/form-data with the correct boundary automatically.
    const isFormData = req.body instanceof FormData;
    const apiReq = req.clone({
      url: `${runtimeConfig.apiUrl}${req.url}`,
      ...(isFormData ? {} : { setHeaders: { 'Content-Type': 'application/json' } })
    });
    return next(apiReq);
  }

  return next(req);
};
