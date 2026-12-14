import type { FullConfig } from '@playwright/test';
import { setUp } from '../global-setup';

export default function globalSetup(config: FullConfig) {
  return setUp(config, { requireBurst: false });
}
