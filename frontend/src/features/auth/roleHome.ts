import type { Role } from '../../shared/api/client';
import { texts } from '../../shared/texts';

export function roleLabel(role: Role): string {
  switch (role) {
    case 'Admin':
      return texts.roleAdmin;
    case 'SafetySpecialist':
      return texts.roleSafetySpecialist;
    case 'Viewer':
      return texts.roleViewer;
    case 'Participant':
      return texts.roleParticipant;
  }
}

export function roleHomePath(role: Role): string {
  return role === 'Viewer' ? '/screen' : '/';
}
