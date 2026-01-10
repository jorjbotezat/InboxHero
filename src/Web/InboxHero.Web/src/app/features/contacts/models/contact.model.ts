export interface Contact {
  id: string;
  tenantId: string;
  email: string;
  firstName?: string;
  lastName?: string;
  createdAt: string;
  lastModifiedAt?: string;
}

export interface CreateContactRequest {
  email: string;
  firstName?: string;
  lastName?: string;
}

export interface UpdateContactRequest {
  firstName?: string;
  lastName?: string;
}
