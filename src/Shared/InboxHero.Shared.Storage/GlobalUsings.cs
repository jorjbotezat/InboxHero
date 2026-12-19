global using System.Buffers;
global using System.Buffers.Text;
global using System.Collections.Concurrent;
global using System.Globalization;
global using System.Runtime.CompilerServices;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Threading.Channels;

global using Azure.Storage.Blobs;
global using Azure.Storage.Blobs.Models;

global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Realtime;

global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;

global using StackExchange.Redis;
