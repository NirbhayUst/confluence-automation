# Security: rules for sensitive data and secure design

The sensitive-data scanner in the code is the real control: a document that matches it is blocked before any model sees it. These rules cover what the model writes.

1. **No secrets in outputs.** Never write passwords, API keys, tokens, connection strings, certificates or private keys, even if a source contains one.
2. **No credentials or access details.** Do not reproduce usernames paired with passwords, internal hostnames with credentials, or URLs that carry keys.
3. **Mask personal and customer data.** Replace identifiers such as card numbers, bank account numbers, national ID numbers (SSN, Aadhaar, PAN, passport, driver's licence), phone numbers and e-mail addresses with `[REDACTED-<TYPE>]`. Keep the rule that uses the data; drop the value.
4. **Say so, once.** Where a source contained sensitive data, add an assumption: `[Assumption] Sensitive data present in source and redacted.`
5. **Secure-design principles in design.md.** Where the sources describe a design, state the controls they require: authentication and authorisation, least privilege, encryption in transit and at rest, input validation, audit logging without personal data. Do not add a control the sources do not require; list it under Open Questions instead.
6. **Never widen access.** Do not propose a design that exposes data more widely than the sources do.
