using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusLoverFoodPresenter
    {
        private sealed class TemporaryPresentation
        {
            public readonly List<LovePlusLoadedDebugModel> Models = new List<LovePlusLoadedDebugModel>();
            public readonly List<GameObject> Attachments = new List<GameObject>();
            public readonly LovePlusLoverFoodManagerData.TemporaryFood Descriptor;
            public readonly LovePlusLoverFoodManagerState Owner;
            public readonly CancellationTokenSource Cancellation;
            public readonly CancellationToken Token;
            public LovePlusLoadedDebugModel Piece;
            public bool Cleared;
            public TemporaryPresentation(LovePlusLoverFoodManagerState owner,
                LovePlusLoverFoodManagerData.TemporaryFood descriptor, CancellationToken parentToken)
            {
                Owner = owner;
                Descriptor = descriptor;
                Cancellation = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
                Token = Cancellation.Token;
            }
        }
        private TemporaryPresentation temporaryPresentation;
        public int TemporaryPartCount => temporaryPresentation?.Models.Count ?? 0;
        public bool TemporaryPieceVisible => temporaryPresentation?.Piece != null && temporaryPresentation.Piece.Container.activeSelf;

        public async Task ShowTemporaryAsync(LovePlusLoverFoodManagerState value, ScenarioAsyncTicket ticket, Func<GameObject> actor)
        {
            //A delayed callback for a superseded request must not clear a new
            //owner's models before it discovers its ticket is stale.
            if (!value.IsTemporaryPresentationCurrent(ticket)) throw new OperationCanceledException();
            Bind(value);
            ClearTemporary();
            var descriptor = value.TemporaryFood;
            var presentation = new TemporaryPresentation(value, descriptor, cancellation.Token);
            temporaryPresentation = presentation;
            var token = presentation.Token;
            try
            {
                await EnsureLibraries(token);
                RequireCurrentTemporary(presentation, value, ticket);
                for (var i = 0; i < descriptor.ModelIds.Count; i++)
                {
                    var model = await LoadModel(descriptor.ModelIds[i], token);
                    //Every request owns its own list. Even a late continuation
                    //cannot append to, dispose, or complete its replacement.
                    if (!IsCurrentTemporary(presentation, value, ticket))
                    { model.Dispose(); throw new OperationCanceledException(); }
                    presentation.Models.Add(model);
                    var attachment = new GameObject("Food bone attachment " + i, typeof(LovePlusFoodBoneAttachment));
                    attachment.transform.SetParent(parent, false); presentation.Attachments.Add(attachment);
                    attachment.GetComponent<LovePlusFoodBoneAttachment>().Bind(model.Container.transform, actor, descriptor.ModelAuxiliaryValues[i]);
                    model.RegisterLogicalMeshAssociations(new HashSet<int>());
                    if (i == 0 && !value.ObserveTemporaryFirstModel(ticket)) throw new OperationCanceledException();
                }
                if (descriptor.PieceModelId != 0)
                {
                    if (presentation.Models.Count == 0) throw new InvalidDataException("Food piece has no original first model parent.");
                    var piece = await LoadModel(descriptor.PieceModelId, token);
                    if (!IsCurrentTemporary(presentation, value, ticket))
                    { piece.Dispose(); throw new OperationCanceledException(); }
                    presentation.Piece = piece;
                    var transform = piece.Container.transform;
                    //266ca4 creates6ad1d0 beneath the first hand model and
                    //then6ae694 beneath that scene node. Preserve that parent.
                    transform.SetParent(presentation.Models[0].Container.transform, false);
                    transform.localPosition = new Vector3(-descriptor.PiecePosition[0], descriptor.PiecePosition[1], descriptor.PiecePosition[2]) * .01f;
                    transform.localRotation = Quaternion.AngleAxis(-descriptor.PieceRotation[2] * Mathf.Rad2Deg, Vector3.forward) *
                        Quaternion.AngleAxis(-descriptor.PieceRotation[1] * Mathf.Rad2Deg, Vector3.up) *
                        Quaternion.AngleAxis(descriptor.PieceRotation[0] * Mathf.Rad2Deg, Vector3.right);
                    transform.localScale = new Vector3(descriptor.PieceScale[0], descriptor.PieceScale[1], descriptor.PieceScale[2]);
                    piece.Container.AddComponent<LovePlusFoodPiecePresentation>().Bind(value,
                        presentation.Models[0].Container.transform, transform.localPosition);
                    piece.Container.SetActive(false);
                }
                RequireCurrentTemporary(presentation, value, ticket);
                ApplyTemporaryPortions();
                foreach (var model in presentation.Models) model.Container.SetActive(true);
                if (!value.CompleteTemporaryPresentation(ticket)) throw new OperationCanceledException();
                ApplyTemporaryState();
            }
            catch
            {
                if (ReferenceEquals(temporaryPresentation, presentation)) temporaryPresentation = null;
                ClearTemporary(presentation);
                throw;
            }
        }

        private bool IsCurrentTemporary(TemporaryPresentation presentation, LovePlusLoverFoodManagerState value,
            ScenarioAsyncTicket ticket)
        {
            return !disposed && !presentation.Token.IsCancellationRequested &&
                ReferenceEquals(temporaryPresentation, presentation) && ReferenceEquals(owner, value) &&
                ReferenceEquals(value.TemporaryFood, presentation.Descriptor) && value.IsTemporaryPresentationCurrent(ticket);
        }
        private void RequireCurrentTemporary(TemporaryPresentation presentation, LovePlusLoverFoodManagerState value,
            ScenarioAsyncTicket ticket)
        {
            if (!IsCurrentTemporary(presentation, value, ticket)) throw new OperationCanceledException();
        }

        private void ApplyTemporaryState()
        {
            var piece = temporaryPresentation?.Piece;
            if (piece != null)
            {
                piece.Container.SetActive(owner != null && owner.PieceVisible);
                piece.Container.GetComponent<LovePlusFoodPiecePresentation>().Sample();
            }
        }

        private void ApplyTemporaryPortions()
        {
            var presentation = temporaryPresentation;
            var descriptor = owner?.TemporaryFood;
            if (presentation == null || !ReferenceEquals(descriptor, presentation.Descriptor) ||
                descriptor.MetadataId == 0 || presentation.Models.Count == 0) return;
            var groups = LovePlusFoodPresentationResources.Get(descriptor.MetadataId).MeshGroups;
            for (var i = 0; i < descriptor.Nodes.Count; i++)
            {
                if (!groups.TryGetValue(descriptor.Nodes[i], out var meshes)) continue;
                foreach (var mesh in meshes)
                    if (presentation.Models[0].SetLogicalMeshVisible(mesh, descriptor.Consumed <= i) == 0)
                        throw new InvalidDataException("Temporary food META mesh is absent: " + mesh);
            }
        }

        private void ClearTemporary()
        {
            var presentation = temporaryPresentation;
            temporaryPresentation = null;
            ClearTemporary(presentation);
        }
        private static void ClearTemporary(TemporaryPresentation presentation)
        {
            if (presentation == null || presentation.Cleared) return;
            presentation.Cleared = true;
            presentation.Owner.ObserveTemporaryModelsReleased(presentation.Descriptor);
            presentation.Cancellation.Cancel(); presentation.Cancellation.Dispose();
            presentation.Piece?.Dispose(); presentation.Piece = null;
            foreach (var model in presentation.Models) model.Dispose(); presentation.Models.Clear();
            foreach (var attachment in presentation.Attachments)
                if (attachment != null)
                {
                    attachment.SetActive(false);
                    if (Application.isPlaying) UnityEngine.Object.Destroy(attachment);
                    else UnityEngine.Object.DestroyImmediate(attachment);
                }
            presentation.Attachments.Clear();
        }
    }
}
