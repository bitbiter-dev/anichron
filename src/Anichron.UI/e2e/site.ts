import { devices } from '@playwright/test';

export const site = {
  baseURL: process.env.E2E_BASE_URL ?? 'https://localhost:8443',
  ignoreHTTPSErrors: true,
};

export const phoneScreen = { width: 393, height: 852 };

export const iphone = { name: 'webkit-iphone', use: devices['iPhone 16'] };
