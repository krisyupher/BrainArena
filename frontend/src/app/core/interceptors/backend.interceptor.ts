import { HttpInterceptorFn } from '@angular/common/http';
import { backendUrl } from '../backend';

export const backendInterceptor: HttpInterceptorFn = (req, next) => next(req.clone({ url: backendUrl(req.url) }));
